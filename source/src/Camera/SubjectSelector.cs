using System;
using System.Collections.Generic;

namespace Gaffer.Camera
{
    /// <summary>
    /// Decides which detected face is "you" when more than one is visible, and keeps that decision
    /// stable.
    ///
    /// Picking the largest face every frame independently is what makes a camera lunge at a colleague
    /// who walks behind you: for a second or two they are nearer than you, so they are bigger, and the
    /// shot follows them and then comes back. Two moves nobody wanted.
    ///
    /// So the subject is remembered and matched frame to frame by position and size. A face that
    /// appears somewhere else is a different person and is ignored, however large. The subject only
    /// changes when the tracked one has been gone for a while, or when someone else has been clearly
    /// more prominent for long enough that they are evidently the new subject rather than a passer-by.
    ///
    /// Pure and clock-free, so all of that is testable without a camera.
    /// </summary>
    public sealed class SubjectSelector
    {
        /// <summary>
        /// How far the subject may move between sightings before a candidate stops being considered
        /// the same person, as a multiple of their own face height. Generous: at three frames a second
        /// somebody can cover real ground between detections, and losing the identity is worse than
        /// briefly matching the wrong face.
        /// </summary>
        private const double MatchRadiusInFaceHeights = 3.0;

        /// <summary>Size ratio outside which a candidate is too different to be the same face.</summary>
        private const double MatchSizeRatio = 2.2;

        /// <summary>A rival must be this much larger than the subject to be a takeover candidate.</summary>
        private const double TakeoverSizeRatio = 1.7;

        private readonly double _switchAfterSeconds;

        private double _centreX;
        private double _centreY;
        private double _height;
        private bool _hasSubject;
        private double _missingFor;
        private double _rivalDominantFor;

        public SubjectSelector() : this(2.5)
        {
        }

        /// <param name="switchAfterSeconds">
        /// How long the subject must be absent, or a rival dominant, before the subject changes.
        /// </param>
        public SubjectSelector(double switchAfterSeconds)
        {
            _switchAfterSeconds = Math.Max(0, switchAfterSeconds);
        }

        /// <summary>Whether a subject is currently being followed.</summary>
        public bool HasSubject { get { return _hasSubject; } }

        public void Forget()
        {
            _hasSubject = false;
            _missingFor = 0;
            _rivalDominantFor = 0;
        }

        /// <summary>
        /// Chooses the subject from this frame's detections, or <see cref="FaceObservation.None"/> when
        /// the tracked subject is not among them. Returning None rather than someone else is what lets
        /// the caller coast through a brief loss instead of reframing onto a bystander.
        /// </summary>
        public FaceObservation Select(IList<FaceObservation> candidates, double deltaSeconds)
        {
            if (candidates == null || candidates.Count == 0)
            {
                _missingFor += deltaSeconds;
                if (_missingFor >= _switchAfterSeconds)
                    Forget();
                return FaceObservation.None;
            }

            if (!_hasSubject)
                return Adopt(Largest(candidates));

            FaceObservation match = BestMatch(candidates);
            if (match == null)
            {
                // The subject is not in this frame. Hold the identity for a while - looking down or
                // turning away drops the detection without anybody having left - and only then start
                // again with whoever is present.
                _missingFor += deltaSeconds;
                _rivalDominantFor = 0;
                if (_missingFor < _switchAfterSeconds)
                    return FaceObservation.None;

                Forget();
                return Adopt(Largest(candidates));
            }

            _missingFor = 0;

            // Somebody markedly nearer than the subject, for long enough to be deliberate, takes over.
            FaceObservation largest = Largest(candidates);
            bool rivalDominant = !ReferenceEquals(largest, match)
                                 && largest.Height > match.Height * TakeoverSizeRatio;
            _rivalDominantFor = rivalDominant ? _rivalDominantFor + deltaSeconds : 0;

            if (_rivalDominantFor >= _switchAfterSeconds)
            {
                Forget();
                return Adopt(largest);
            }

            return Adopt(match);
        }

        private FaceObservation Adopt(FaceObservation face)
        {
            if (face == null || !face.Found)
                return FaceObservation.None;

            _centreX = face.CentreX;
            _centreY = face.CentreY;
            _height = face.Height;
            _hasSubject = true;
            _missingFor = 0;
            return face;
        }

        /// <summary>Closest candidate that is plausibly the same person, or null if none is.</summary>
        private FaceObservation BestMatch(IList<FaceObservation> candidates)
        {
            double radius = Math.Max(0.05, _height * MatchRadiusInFaceHeights);
            FaceObservation best = null;
            double bestDistance = double.MaxValue;

            foreach (FaceObservation face in candidates)
            {
                if (face == null || !face.Found || face.Height <= 0)
                    continue;

                double ratio = face.Height > _height
                    ? face.Height / Math.Max(1e-6, _height)
                    : _height / Math.Max(1e-6, face.Height);
                if (ratio > MatchSizeRatio)
                    continue;

                double dx = face.CentreX - _centreX;
                double dy = face.CentreY - _centreY;
                double distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance > radius || distance >= bestDistance)
                    continue;

                bestDistance = distance;
                best = face;
            }

            return best;
        }

        private static FaceObservation Largest(IList<FaceObservation> candidates)
        {
            FaceObservation best = null;
            foreach (FaceObservation face in candidates)
            {
                if (face == null || !face.Found)
                    continue;
                if (best == null || face.Height > best.Height)
                    best = face;
            }
            return best;
        }
    }
}
