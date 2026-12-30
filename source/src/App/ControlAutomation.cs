using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Gaffer.App
{
    /// <summary>
    /// UI Automation peers for the two hand-drawn controls.
    ///
    /// Both are FrameworkElement subclasses drawn with a DrawingContext rather than composed from
    /// WPF controls, which keeps them light - but without these peers a screen reader finds a blank
    /// rectangle where the switch or slider is.
    /// </summary>
    public sealed class ToggleSwitchAutomationPeer : FrameworkElementAutomationPeer, IToggleProvider
    {
        private readonly ToggleSwitch _owner;

        public ToggleSwitchAutomationPeer(ToggleSwitch owner) : base(owner)
        {
            _owner = owner;
        }

        public ToggleState ToggleState
        {
            get { return _owner.IsOn ? ToggleState.On : ToggleState.Off; }
        }

        public void Toggle()
        {
            if (_owner.IsEnabled)
                _owner.ToggleFromUser();
        }

        public override object GetPattern(PatternInterface patternInterface)
        {
            return patternInterface == PatternInterface.Toggle ? this : base.GetPattern(patternInterface);
        }

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.Button;
        }

        protected override string GetClassNameCore()
        {
            return "ToggleSwitch";
        }

        protected override bool IsContentElementCore()
        {
            return true;
        }
    }

    public sealed class SliderTrackAutomationPeer : FrameworkElementAutomationPeer, IRangeValueProvider
    {
        private readonly SliderTrack _owner;

        public SliderTrackAutomationPeer(SliderTrack owner) : base(owner)
        {
            _owner = owner;
        }

        public bool IsReadOnly { get { return !_owner.IsEnabled; } }
        public double Minimum { get { return 0; } }
        public double Maximum { get { return 1; } }
        public double Value { get { return _owner.Value; } }
        public double SmallChange { get { return _owner.Step; } }
        public double LargeChange { get { return _owner.Step * 4; } }

        public void SetValue(double value)
        {
            if (_owner.IsEnabled)
                _owner.SetValueFromAutomation(value);
        }

        public override object GetPattern(PatternInterface patternInterface)
        {
            return patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);
        }

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.Slider;
        }

        protected override string GetClassNameCore()
        {
            return "Slider";
        }

        protected override bool IsContentElementCore()
        {
            return true;
        }
    }
}
