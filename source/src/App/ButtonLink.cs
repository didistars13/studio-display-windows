using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;

namespace Gaffer.App
{
    /// <summary>
    /// The door for buttons: a Stream Deck (or anything else on this computer) can see what the
    /// app is doing and tell it what to do, without starting a program for every press.
    ///
    /// It is a named pipe, <c>\\.\pipe\StudioDisplay</c>, open to the signed-in user only and
    /// never over the network. Each side writes one line of JSON at a time.
    ///
    /// The app writes its state when somebody connects and each time something changes:
    ///   {"connected":true,"level":0.35,"nits":63,"mode":"manual","dark":false,"follow":true, ...}
    /// The other side writes wishes:
    ///   {"do":"dark"}                         screen off, or back on if it is off
    ///   {"do":"mode","to":"auto"}             auto, schedule, manual
    ///   {"do":"level","by":0.02}              brighter or dimmer by hand (or "to":0.5)
    ///   {"do":"follow"} {"do":"blur"} {"do":"lid"} {"do":"mic"}      each switches over
    ///   {"do":"zoom","by":0.05} {"do":"blurStrength","by":0.05} {"do":"clock","by":0.02}
    ///   {"do":"camera"}                       opens or closes the "Show camera" window
    ///   {"do":"deckLight","by":0.02}          the Stream Deck's own light (or "to":0.8)
    /// </summary>
    public sealed class ButtonLink : IDisposable
    {
        public const string PipeName = "StudioDisplay";

        private readonly Dispatcher _dispatcher;
        private readonly Func<string> _state;
        private readonly Action<string, string, string> _wish;
        private readonly List<Client> _clients = new List<Client>();
        private string _lastState;
        private volatile bool _closed;

        /// <param name="state">Asked on the app's own thread: the state as one line of JSON.</param>
        /// <param name="wish">Called on the app's own thread with what to do, "to" and "by" (either may be null).</param>
        public ButtonLink(Dispatcher dispatcher, Func<string> state, Action<string, string, string> wish)
        {
            _dispatcher = dispatcher;
            _state = state;
            _wish = wish;
        }

        public int Listeners
        {
            get { lock (_clients) return _clients.Count; }
        }

        /// <summary>A line for the log when somebody comes to the door or leaves (from any thread).</summary>
        public event Action<string> Noted;

        /// <summary>Somebody new is at the door (raised on the app's own thread).</summary>
        public event Action Came;

        private void Note(string line)
        {
            Action<string> handler = Noted;
            if (handler != null)
            {
                try { handler(line); }
                catch (Exception) { }
            }
        }

        public void Start()
        {
            var thread = new Thread(Accept) { IsBackground = true, Name = "ButtonLink" };
            thread.Start();
        }

        /// <summary>Call on the app's own thread, a few times a second: tells everybody when something changed.</summary>
        public void Publish()
        {
            if (_closed || Listeners == 0)
                return;
            string state = _state();
            if (state == _lastState)
                return;
            _lastState = state;
            lock (_clients)
            {
                foreach (Client client in _clients)
                    client.Post(state);
            }
        }

        public void Dispose()
        {
            _closed = true;
            lock (_clients)
            {
                foreach (Client client in _clients)
                    client.Close();
                _clients.Clear();
            }
        }

        private void Accept()
        {
            while (!_closed)
            {
                NamedPipeServerStream pipe = null;
                try
                {
                    pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous, 4096, 16384, OnlyMe());
                    pipe.WaitForConnection();

                    var client = new Client(pipe);
                    lock (_clients)
                        _clients.Add(client);
                    Note("somebody came to the door (" + Listeners + " there now)");
                    new Thread(() => Read(client)) { IsBackground = true, Name = "ButtonLink reader" }.Start();
                    new Thread(client.Write) { IsBackground = true, Name = "ButtonLink writer" }.Start();
                    _dispatcher.BeginInvoke(new Action(() =>
                    {
                        Action came = Came;
                        if (came != null)
                            came();
                        _lastState = _state();
                        client.Post(_lastState);
                    }));
                }
                catch (Exception)
                {
                    if (pipe != null)
                        pipe.Dispose();
                    Thread.Sleep(500);
                }
            }
        }

        private void Read(Client client)
        {
            try
            {
                using (var reader = new StreamReader(client.Pipe, new UTF8Encoding(false), false, 1024, true))
                {
                    string line;
                    while (!_closed && (line = reader.ReadLine()) != null)
                    {
                        if (line.Length == 0 || line.Length > 512)
                            continue;
                        string what = Field(line, "do"), to = Field(line, "to"), by = Field(line, "by");
                        if (what != null)
                            _dispatcher.BeginInvoke(new Action(() => _wish(what, to, by)));
                    }
                }
            }
            catch (Exception)
            {
            }
            lock (_clients)
                _clients.Remove(client);
            client.Close();
            if (!_closed)
                Note("somebody left the door (" + Listeners + " there now)");
        }

        /// <summary>The signed-in user may talk to the app; nobody may from another computer.</summary>
        private static PipeSecurity OnlyMe()
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,
                PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl, AccessControlType.Deny));
            return security;
        }

        /// <summary>One value out of a small flat line of JSON; numbers and words alike come back as text.</summary>
        public static string Field(string json, string name)
        {
            Match match = Regex.Match(json, "\"" + Regex.Escape(name) + "\"\\s*:\\s*(\"(?<s>[^\"]{0,64})\"|(?<n>-?[0-9.eE+-]{1,24})|(?<b>true|false))");
            if (!match.Success)
                return null;
            if (match.Groups["s"].Success) return match.Groups["s"].Value;
            if (match.Groups["n"].Success) return match.Groups["n"].Value;
            return match.Groups["b"].Value;
        }

        /// <summary>Builds the line of JSON the app sends: Add("level", 0.35).Add("mode", "auto") ...</summary>
        public sealed class Line
        {
            private readonly StringBuilder _text = new StringBuilder("{");

            public Line Add(string name, bool value)
            {
                return Raw(name, value ? "true" : "false");
            }

            public Line Add(string name, double value)
            {
                return Raw(name, double.IsNaN(value) || double.IsInfinity(value)
                    ? "0"
                    : Math.Round(value, 4).ToString(CultureInfo.InvariantCulture));
            }

            public Line Add(string name, string value)
            {
                var safe = new StringBuilder();
                foreach (char c in value ?? string.Empty)
                {
                    if (c == '"' || c == '\\') safe.Append('\\').Append(c);
                    else if (c >= ' ') safe.Append(c);
                }
                return Raw(name, "\"" + safe + "\"");
            }

            private Line Raw(string name, string value)
            {
                if (_text.Length > 1)
                    _text.Append(',');
                _text.Append('"').Append(name).Append("\":").Append(value);
                return this;
            }

            public override string ToString()
            {
                return _text + "}";
            }
        }

        private sealed class Client
        {
            // What the other side has not read yet waits here. A side that stops reading loses
            // the oldest lines; the app's own thread never waits for anybody.
            private readonly BlockingCollection<string> _outbox = new BlockingCollection<string>(16);

            public Client(NamedPipeServerStream pipe)
            {
                Pipe = pipe;
            }

            public NamedPipeServerStream Pipe { get; private set; }

            public void Post(string line)
            {
                if (_outbox.IsAddingCompleted)
                    return;
                while (!_outbox.TryAdd(line))
                {
                    string dropped;
                    if (!_outbox.TryTake(out dropped))
                        break;
                }
            }

            public void Write()
            {
                try
                {
                    foreach (string line in _outbox.GetConsumingEnumerable())
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                        Pipe.Write(bytes, 0, bytes.Length);
                        Pipe.Flush();
                    }
                }
                catch (Exception)
                {
                }
            }

            public void Close()
            {
                try { _outbox.CompleteAdding(); } catch (Exception) { }
                try { Pipe.Dispose(); } catch (Exception) { }
            }
        }
    }
}
