using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModel.Model;
using BuildingModel.Statics;
using NDS_WoodLibrary.NDS2018;

namespace LoadManager
{
    /// <summary>
    /// The framing's own weight (owner 2026-11-12: the self weight of the members, throughout): a floor's joists and a flat
    /// roof's rafters, from the model's size and spacing and the framing's species (<see cref="ModelDefaults"/>), spread over the
    /// floor as a dead load (psf) on top of the dead load entered, which is then the rest: the sheathing, finishes, ceiling.
    /// The load path adds it on every framed level (<see cref="GravityLoadPath"/>), and the joist check puts each joist's own
    /// weight on it (WoodFraming's <c>JoistCheck</c>): the same weight.
    /// </summary>
    public static class FramingWeight
    {
        /// <summary>The framing's species (the model's <see cref="ModelDefaults.StudSpecies"/>; DF-L when not one known).</summary>
        public static Species SpeciesOf(Building b) =>
            Enum.TryParse(b?.Defaults?.StudSpecies, out Species sp) ? sp : Species.DouglasFirLarch;

        /// <summary>The joists' or rafters' nominal size on a level (null: none laid out there: the ground, a hip roof).</summary>
        public static string SizeOn(Building b, Level lv)
        {
            if (b == null || lv == null || lv.Elevation <= 0) return null;
            bool roof = Joists.IsRoof(b, lv);
            if (roof && Joists.NotLaidOut(b, lv) != null) return null;
            return roof ? b.Defaults?.RafterSize : b.Defaults?.FloorJoistSize;
        }

        /// <summary>One joist's or rafter's own weight on a level (plf; 0 when none or a size not known).</summary>
        public static double PlfOn(Building b, Level lv)
        {
            string size = SizeOn(b, lv);
            if (string.IsNullOrEmpty(size)) return 0;
            try { return SpeciesInfo.WeightPlf(SpeciesOf(b), size); }
            catch (ArgumentException) { return 0; }
        }

        /// <summary>A beam's own weight (plf) by its size (<see cref="Beam.Size"/>, plies and all); 0 when it is not sized.</summary>
        public static double BeamPlf(Building b, Beam m)
        {
            if (string.IsNullOrEmpty(m?.Size)) return 0;
            try { return SpeciesInfo.WeightPlf(SpeciesOf(b), m.Size); }
            catch (ArgumentException) { return 0; }
        }

        /// <summary>
        /// The level's framing over its floor (psf), by each framed diaphragm's system (HEIGHTS-RULES H7): sawn joists their
        /// weight over the spacing (on the slope for rafters); trusses and I-joists the maker's weight entered in Model defaults
        /// (<see cref="ModelDefaults.TrussWeightPsf"/>, <see cref="ModelDefaults.IJoistWeightPsf"/>), the sawn size's standing in
        /// where none is entered (<see cref="StandIns"/>); a sloped roof's level its rafters. A level framed by more than one: the heaviest, everywhere on it (the
        /// load path spreads one framing weight over a level; conservative, as the owner's LoadPath rule).
        /// </summary>
        public static double PsfOn(Building b, Level lv)
        {
            double sawn = SawnPsfOn(b, lv);
            // a sloped roof's level: its rafters (its diaphragm's framing is the ceiling under them, CeilingPsfOn)
            if (Joists.IsRoof(b, lv) && b.Roof != null && b.Roof.IsSloped) return sawn;
            var systems = SystemsOn(b, lv);
            if (systems.Count == 0) return sawn;
            return systems.Max(s => ByOthersPsf(b, s) is double p && p > 0 ? p : s == FloorSystem.Trusses && TrussEstimatePsf(b) > 0 ? TrussEstimatePsf(b) : sawn);
        }

        /// <summary>The sawn joists' or rafters' weight over the floor (psf): a joist's weight over the spacing.</summary>
        public static double SawnPsfOn(Building b, Level lv)
        {
            double plf = PlfOn(b, lv);
            return plf > 0 ? plf / Joists.SpacingOf(b, lv) * SlopeFactor(b, lv) : 0;
        }

        /// <summary>The systems framing the level's diaphragms (those with framing laid out).</summary>
        public static List<FloorSystem> SystemsOn(Building b, Level lv) =>
            b == null || lv == null ? new List<FloorSystem>() :
            b.Diaphragms.Where(d => d.LevelId == lv.Id && d.Framing != null && d.Framing.Count > 0).Select(d => d.System).Distinct().ToList();

        private static double? ByOthersPsf(Building b, FloorSystem s) =>
            s == FloorSystem.Trusses ? b?.Defaults?.TrussWeightPsf : s == FloorSystem.IJoists ? b?.Defaults?.IJoistWeightPsf : (double?)null;

        /// <summary>
        /// A truss's own weight over the floor until the maker's is entered (psf; BuildingModel HEIGHTS-RULES H7a, owner 2026-11-18):
        /// two chords and 45° webs (√2 ft of web a foot of span) of <see cref="ModelDefaults.TrussLumberSize"/>, at the framing
        /// species' weight, over the truss spacing. 0 when the lumber is not a known size.
        /// </summary>
        public static double TrussEstimatePsf(Building b)
        {
            string size = b?.Defaults?.TrussLumberSize;
            if (string.IsNullOrEmpty(size)) return 0;
            try { return (2 + Math.Sqrt(2)) * SpeciesInfo.WeightPlf(SpeciesOf(b), size) / Joists.TrussSpacingOf(b); }
            catch (ArgumentException) { return 0; }
        }

        /// <summary>The levels' trusses weighed by their lumber (H7a; no maker's weight entered).</summary>
        public static bool TrussesEstimated(Building b, Level lv) =>
            !(Joists.IsRoof(b, lv) && b.Roof != null && b.Roof.IsSloped) && SystemsOn(b, lv).Contains(FloorSystem.Trusses) && !(b?.Defaults?.TrussWeightPsf > 0) && TrussEstimatePsf(b) > 0;

        /// <summary>The by-others systems on the level whose weight is not entered (the sawn size's standing in): "trusses", "I-joists".</summary>
        public static List<string> StandIns(Building b, Level lv) =>
            Joists.IsRoof(b, lv) && b.Roof != null && b.Roof.IsSloped ? new List<string>() : SystemsOn(b, lv).Where(s => s != FloorSystem.Sawn && !(ByOthersPsf(b, s) > 0) && !(s == FloorSystem.Trusses && TrussEstimatePsf(b) > 0)).Select(s => s == FloorSystem.Trusses ? "trusses" : "I-joists").ToList();

        /// <summary>
        /// A sloped roof's dead load on plan for each psf on its slope: 1 / cos θ (owner 2026-11-12: the dead load acts on the
        /// roof's surface, the roof live load and snow on its horizontal projection, ASCE 7 4.8 and 7.1); 1 elsewhere.
        /// </summary>
        /// <summary>A gable's or hip's ceiling joists on its roof level: their size (null: none: a flat roof, or turned off).</summary>
        public static string CeilingJoistSizeOn(Building b, Level lv) =>
            b?.Roof != null && b.Roof.HasCeilingJoists && lv != null && Joists.IsRoof(b, lv) ? b.Defaults?.CeilingJoistSize : null;

        /// <summary>The ceiling joists' own weight over the ceiling (psf on plan, at the rafters' spacing; 0: none).</summary>
        public static double CeilingPsfOn(Building b, Level lv)
        {
            string size = CeilingJoistSizeOn(b, lv);
            if (string.IsNullOrEmpty(size)) return 0;
            try { return SpeciesInfo.WeightPlf(SpeciesOf(b), size) / Joists.SpacingOf(b, lv); }
            catch (ArgumentException) { return 0; }
        }

        public static double SlopeFactor(Building b, Level lv)
        {
            var r = b?.Roof;
            if (r == null || !r.IsSloped || !Joists.IsRoof(b, lv) || !(r.Pitch > 0 && r.Pitch < 90)) return 1;
            return 1 / Math.Cos(r.Pitch * Math.PI / 180);
        }
    }
}
