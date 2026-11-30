using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModel.Geometry;
using BuildingModel.Model;
using BuildingModel.Statics;
using BuildingModel.Checks;

namespace LoadManager
{
    /// <summary>A concentrated load on a wall's top or along a beam: a beam's end, a column's base.</summary>
    public sealed class ConcentratedLoad
    {
        /// <summary>Where it is on the plan.</summary>
        public Point2 Where { get; set; }
        /// <summary>How far along the wall or beam from its start (ft).</summary>
        public double At { get; set; }
        public PointLoad Load { get; set; } = new PointLoad();
        /// <summary>What brings it ("BM1", "C2"), and the wall it came down through when it came from above ("BM1 via W7").</summary>
        public string From { get; set; }
        /// <summary>The member it comes straight from: the wall whose post it is, the beam whose end, the column whose base (the other end of its pair).</summary>
        public string Source { get; set; }
        /// <summary>A post at the bottom of a wall: the member it lands on (null: nothing drawn, or the foundation).</summary>
        public string Onto { get; set; }

        public override string ToString() => $"{From} at {At:0.##} ft: {Load}";
    }

    /// <summary>What lands on a wall's top on one story, by the gravity load path.</summary>
    public sealed class WallTopLoad
    {
        public string WallId { get; set; }
        /// <summary>The level on top of the story (the one the wall carries).</summary>
        public string LevelId { get; set; }
        /// <summary>The most along the wall (plf), or the load entered by hand (<see cref="Entered"/>).</summary>
        public LineLoad Load { get; set; } = new LineLoad();
        /// <summary>Its share of the level's floor or roof (plf, the most along the wall).</summary>
        public LineLoad FromLevel { get; set; } = new LineLoad();
        /// <summary>What the wall or walls standing on it bring down, with their own weight (plf, the most along it).</summary>
        public LineLoad FromAbove { get; set; } = new LineLoad();
        /// <summary>How <see cref="FromLevel"/>, <see cref="FromAbove"/> and <see cref="Load"/> vary along the wall (from its start), for the foundation.</summary>
        public LoadProfile FromLevelProfile { get; set; } = new LoadProfile();
        public LoadProfile FromAboveProfile { get; set; } = new LoadProfile();
        public LoadProfile Profile { get; set; } = new LoadProfile();
        /// <summary>What the load path finds: <see cref="FromLevel"/> + <see cref="FromAbove"/>.</summary>
        public LineLoad Computed { get; set; } = new LineLoad();
        /// <summary>True when <see cref="Load"/> is the one entered by hand (it replaces <see cref="Computed"/>, and goes on down from there).</summary>
        public bool Entered { get; set; }
        /// <summary>The tributary width of the level's framing (ft), the least and the most along the wall.</summary>
        public double TributaryMin { get; set; }
        public double TributaryMax { get; set; }
        /// <summary>The longest span of the framing landing on it (ft): to the next wall or beam across the span (to the edge with none on either side).</summary>
        public double FramingSpan { get; set; }
        /// <summary>The walls standing on it ("W7").</summary>
        public List<string> Above { get; } = new List<string>();
        /// <summary>Each wall standing on it (its id): what it brings down onto this wall, along this wall (from its start), with its weight.</summary>
        public Dictionary<string, LoadProfile> AboveParts { get; } = new Dictionary<string, LoadProfile>();
        /// <summary>The load zones its tributary strip reaches ("Deck").</summary>
        public List<string> Zones { get; } = new List<string>();
        /// <summary>Beam ends and columns landing on it, here or on a wall above that stands on it (each needs a post).</summary>
        public List<ConcentratedLoad> Points { get; } = new List<ConcentratedLoad>();
        /// <summary>Those of <see cref="Points"/> landing at this level (not brought down through the wall's own story above).</summary>
        public List<ConcentratedLoad> Here { get; } = new List<ConcentratedLoad>();
        public List<string> Notes { get; } = new List<string>();

        /// <summary>One line: "tributary 6 to 10 ft; plus the wall above W7; 2 concentrated loads".</summary>
        public string Describe()
        {
            string t = TributaryMax <= 0 ? "no floor or roof bears on it" :
                Math.Abs(TributaryMax - TributaryMin) < 0.005 ? $"tributary {TributaryMax:0.##} ft" : $"tributary {TributaryMin:0.##} to {TributaryMax:0.##} ft";
            return t + (Above.Count > 0 ? "; plus the wall" + (Above.Count > 1 ? "s" : "") + " above " + string.Join(", ", Above) : "")
                     + (Zones.Count > 0 ? "; load zone" + (Zones.Count > 1 ? "s " : " ") + string.Join(", ", Zones) : "")
                     + (Points.Count > 0 ? $"; {Points.Count} concentrated load{(Points.Count > 1 ? "s" : "")}" : "");
        }
    }

    /// <summary>A part-length line load on a beam: a wall standing on it.</summary>
    public sealed class PartialLoad
    {
        public string From { get; set; }
        /// <summary>From and to, along the beam from its start (ft).</summary>
        public double A { get; set; }
        public double B { get; set; }
        public LineLoad Load { get; set; } = new LineLoad();
    }

    /// <summary>A beam's loads and its end reactions (simple span), by the gravity load path.</summary>
    public sealed class BeamLoad
    {
        public string BeamId { get; set; }
        public string LevelId { get; set; }
        public double Span { get; set; }
        /// <summary>Its own weight (plf, dead, over its length: owner 2026-11-12, the framing's weight always); 0 when it is not sized.</summary>
        public double OwnPlf { get; set; }
        /// <summary>Why it is steel (<see cref="SteelBeams.Why"/>, owner 2026-11-23); null when wood. Its <see cref="OwnPlf"/> is then the steel starter weight.</summary>
        public string Steel { get; set; }
        /// <summary>Its share of the level's floor or roof (plf, the most along it: for the tables).</summary>
        public LineLoad FromLevel { get; set; } = new LineLoad();
        /// <summary>
        /// How that share varies along it (from its start): each step a load of its own in the reactions (owner: every load
        /// on a beam taken on its own, never the largest over the span). Empty: none found (then <see cref="FromLevel"/> over the span).
        /// </summary>
        public LoadProfile FromLevelProfile { get; set; } = new LoadProfile();
        public double TributaryMin { get; set; }
        public double TributaryMax { get; set; }
        /// <summary>The longest span of the framing landing on it (ft).</summary>
        public double FramingSpan { get; set; }
        /// <summary>The load zones its tributary strip reaches.</summary>
        public List<string> Zones { get; } = new List<string>();
        /// <summary>Walls standing on it.</summary>
        public List<PartialLoad> Partials { get; } = new List<PartialLoad>();
        /// <summary>Beams framing into it and columns standing on it.</summary>
        public List<ConcentratedLoad> Points { get; } = new List<ConcentratedLoad>();
        /// <summary>
        /// What holds it up, in order along it: every wall it crosses or rests on, every column under it, and at an end with
        /// neither, a beam (owner 2026-11-10: supports anywhere, an end past the last one a cantilever). Each with its reaction.
        /// </summary>
        public List<BeamSupport> Supports { get; } = new List<BeamSupport>();
        /// <summary>False: fewer than two supports, it cannot stand (a mechanism); its load is not traced down.</summary>
        public bool Stands { get; set; } = true;
        /// <summary>The support at its start, if one is there (else null).</summary>
        public BeamSupport AtStart => Supports.FirstOrDefault(x => x.Name == "start");
        public BeamSupport AtEnd => Supports.FirstOrDefault(x => x.Name == "end");
        /// <summary>The reaction at its start, nothing when its start is a cantilever's tip.</summary>
        public PointLoad StartReaction => AtStart?.Reaction ?? new PointLoad();
        public PointLoad EndReaction => AtEnd?.Reaction ?? new PointLoad();
        /// <summary>What its start or end bears on (a wall, a column, a beam), or null when nothing is under it.</summary>
        public string StartOn => AtStart?.On;
        public string EndOn => AtEnd?.On;
        /// <summary>The support nearest a point (within <paramref name="within"/> ft), or null.</summary>
        public BeamSupport SupportNear(Point2 p, double within = 1.0) =>
            Supports.Where(x => Math.Sqrt((x.Where.X - p.X) * (x.Where.X - p.X) + (x.Where.Y - p.Y) * (x.Where.Y - p.Y)) <= within)
                    .OrderBy(x => (x.Where.X - p.X) * (x.Where.X - p.X) + (x.Where.Y - p.Y) * (x.Where.Y - p.Y)).FirstOrDefault();
        public List<string> Notes { get; } = new List<string>();
    }

    /// <summary>One support of a beam and its reaction.</summary>
    public sealed class BeamSupport
    {
        /// <summary>"start", "end", or "at 12.5 ft" (from its start): as the shear wall app names its points there.</summary>
        public string Name { get; set; }
        /// <summary>ft from the beam's start.</summary>
        public double At { get; set; }
        public Point2 Where { get; set; }
        /// <summary>The wall, column or beam under it.</summary>
        public string On { get; set; }
        /// <summary>+ up on the beam: what it carries down. − : the beam pulls it up (it must be held down).</summary>
        public PointLoad Reaction { get; set; } = new PointLoad();
    }

    /// <summary>What a wall on the ground or a column puts on the foundation (service level).</summary>
    public sealed class FoundationLoad
    {
        public string Id { get; set; }
        public bool IsWall { get; set; }
        /// <summary>A wall's start, a column's place.</summary>
        public Point2 Where { get; set; }
        public double Length { get; set; }
        /// <summary>A wall's line load at its base (plf, the most along it): its top load and its bottom story's own weight.</summary>
        public LineLoad Line { get; set; } = new LineLoad();
        /// <summary>How a wall's line load at its base varies along it (from its start): <see cref="Line"/> is its largest.</summary>
        public LoadProfile Profile { get; set; } = new LoadProfile();
        /// <summary>The posts in a wall, each down to the foundation.</summary>
        public List<ConcentratedLoad> Points { get; set; } = new List<ConcentratedLoad>();
        /// <summary>A column's load (lb).</summary>
        public PointLoad Point { get; set; } = new PointLoad();
    }

    /// <summary>
    /// One plate's account (a diaphragm's framing one way, or a sloped roof): the floor or roof over its whole area, its area
    /// loads, uses and zones, against what its walls and beams carry from it (owner 2026-11-11: no area load is dropped).
    /// </summary>
    public sealed class AreaCheck
    {
        public string LevelId { get; set; }
        /// <summary>The diaphragm ("D1"), or null for a sloped roof.</summary>
        public string Diaphragm { get; set; }
        /// <summary>"joists W-E" or "rafters S-N".</summary>
        public string Framing { get; set; }
        /// <summary>The plate's area (sq ft, eaves in, openings out).</summary>
        public double Area { get; set; }
        /// <summary>Its area loads over that area (lb).</summary>
        public PointLoad Applied { get; set; } = new PointLoad();
        /// <summary>What the walls and beams under it take from it (lb).</summary>
        public PointLoad Carried { get; set; } = new PointLoad();
        /// <summary>The largest share of any kind not carried (+) or carried twice (−), of what is applied of that kind.</summary>
        public double Off { get; set; }
        public bool Ok => Math.Abs(Off) <= Tolerance;
        /// <summary>How far the two may differ (a share): the sampling along the walls, a quarter foot.</summary>
        public const double Tolerance = 0.005;

        public override string ToString() =>
            $"{Diaphragm ?? "the roof"} ({Framing}): {Area:#,0} sq ft, {Applied} applied, {Carried} carried" +
            (Ok ? "" : $": {Math.Abs(Off):0.#%} of it {(Off > 0 ? "is on no wall or beam" : "is counted twice")}");
    }

    /// <summary>
    /// One plate's area loads as applied, kind by kind, and where each acts (its first moments): the roof's own free body
    /// takes them as E (owner 2026-11-11: the roof is a member). The wind is the uplift pass's (+ down).
    /// </summary>
    public sealed class PlateLoad
    {
        public string LevelId { get; set; }
        public string Diaphragm { get; set; }
        public string Framing { get; set; }
        public double Area { get; set; }
        /// <summary>Its loads (lb), and Σ load × x, Σ load × y (lb·ft) by kind.</summary>
        public PointLoad Total { get; set; } = new PointLoad();
        public PointLoad MomentX { get; set; } = new PointLoad();
        public PointLoad MomentY { get; set; } = new PointLoad();

        /// <summary>Where one kind's resultant acts (null: none of it).</summary>
        public Point2? At(LoadType t)
        {
            double f = Total.Of(t);
            return Math.Abs(f) < 1e-9 ? (Point2?)null : new Point2(MomentX.Of(t) / f, MomentY.Of(t) / f);
        }
    }

    /// <summary>A load on a joist: where (on plan and ft along it), how much, and the member it comes from.</summary>
    public sealed class JoistPoint
    {
        public Point2 Where { get; set; }
        public double At { get; set; }
        public PointLoad Load { get; set; } = new PointLoad();
        public string From { get; set; }
    }

    /// <summary>
    /// One joist (or flat-roof rafter) with something standing on it (owner 2026-11-12: a wall across it, a column or a wall's
    /// post): the points on it and its reactions on its supports, by its own statics (continuous, EI constant, as a beam).
    /// </summary>
    public sealed class JoistLoad
    {
        /// <summary>
        /// The member its level's joists are in the free bodies: the level's ID, or for an attic's floor at a sloped roof's own
        /// level <see cref="GravityLoadPath.AtticOf"/> (the level's ID there is the roof).
        /// </summary>
        public string Member { get; set; }
        public string LevelId { get; set; }
        public string AreaId { get; set; }
        public Point2 Start { get; set; }
        public Point2 End { get; set; }
        public double Length { get; set; }
        public List<JoistPoint> Points { get; } = new List<JoistPoint>();
        /// <summary>A wall running along it (a floor system by others: owner 2026-11-30), a line load on it.</summary>
        public List<JoistLine> Lines { get; } = new List<JoistLine>();
        /// <summary>By others (floor trusses, I-joists): what is on it is allocated to its maker (<see cref="AllocatedLoad"/>).</summary>
        public bool ByOthers { get; set; }
        /// <summary>Its supports, in order along it, each with its reaction (+ up, holding the joist).</summary>
        public List<BeamSupport> Supports { get; } = new List<BeamSupport>();
        public bool Stands { get; set; }
        public override string ToString() => $"joist {AreaId} ({Start.X:0.##}, {Start.Y:0.##}) to ({End.X:0.##}, {End.Y:0.##}): {Points.Count} load(s)";
    }

    /// <summary>A line load on a joist or truss: a wall along it, from <see cref="A"/> to <see cref="B"/> (ft along it), plf.</summary>
    public sealed class JoistLine
    {
        public Point2 Start { get; set; }
        public Point2 End { get; set; }
        public double A { get; set; }
        public double B { get; set; }
        public LineLoad Load { get; set; } = new LineLoad();
        public string From { get; set; }
    }

    /// <summary>
    /// A load handed to a floor system by others (floor trusses, I-joists; owner 2026-11-30: "we should allocate the loads ...
    /// trace the values all the way down"): a point (a brace's foot in an attic, a column, a wall's post) or a line (a wall on
    /// it: across the trusses, or along them, "a line load for trusses to consider"), where it lands on plan and how much. For
    /// the truss maker, and for the drawing of them. The trusses' reactions still go on down by statics.
    /// </summary>
    public sealed class AllocatedLoad
    {
        public string LevelId { get; set; }
        public string AreaId { get; set; }
        /// <summary>The member it comes from (a brace's roof member, a wall, a column).</summary>
        public string From { get; set; }
        public Point2 Start { get; set; }
        public Point2 End { get; set; }
        public bool IsLine { get; set; }
        /// <summary>A point's load (lb), or a line's total.</summary>
        public PointLoad Total { get; set; } = new PointLoad();
        /// <summary>A line's load along it from <see cref="Start"/> (ft, plf); null for a point.</summary>
        public LoadProfile Line { get; set; }
        /// <summary>Along the trusses (a line on the truss under it, or shared by the two either side) or across them.</summary>
        public bool Along { get; set; }
        public override string ToString() => IsLine
            ? $"{From}: a line ({Start.X:0.##}, {Start.Y:0.##}) to ({End.X:0.##}, {End.Y:0.##}), {(Along ? "along" : "across")} the trusses, {Total.Dead:#,0} lb D in all"
            : $"{From}: a point at ({Start.X:0.##}, {Start.Y:0.##}), {Total.Dead:#,0} lb D";
    }

    /// <summary>A beam end or a column landing on a column at a level.</summary>
    public sealed class ColumnLanding
    {
        public string LevelId { get; set; }
        public string From { get; set; }
        /// <summary>The member it comes straight from (a beam, a column, a wall).</summary>
        public string Source { get; set; }
        public PointLoad Load { get; set; } = new PointLoad();
    }

    /// <summary>What a column carries down to its base.</summary>
    public sealed class ColumnLoad
    {
        public string ColumnId { get; set; }
        public PointLoad Load { get; set; } = new PointLoad();
        /// <summary>What lands on it ("BM1 at Level 2").</summary>
        public List<string> From { get; } = new List<string>();
        /// <summary>The same, each with its load and the level it lands at.</summary>
        public List<ColumnLanding> Landings { get; } = new List<ColumnLanding>();
        /// <summary>What it stands on: a wall, a beam, a column, or "the foundation"; null when nothing is drawn under it.</summary>
        public string BaseOn { get; set; }
    }

    /// <summary>
    /// The gravity load path, a first pass: each level's area loads (<see cref="LoadSection.Levels"/>) go to the walls and
    /// beams under it by tributary width — the framing spans one way (the diaphragm's <see cref="Diaphragm.EffectiveSpan"/>;
    /// a sloped roof across its ridge) and each bearing line takes half the distance to the next one on each side, or all
    /// of it to the edge where there is none (an eave, a cantilever, or a support not drawn). Walls standing on a wall
    /// below bring their load and their own weight (<see cref="LoadSection.WallDead"/>) down to it; a wall standing on a
    /// beam loads the beam over its length. Beams are simple spans: their end reactions land on the wall, column or beam
    /// under each end, and columns carry what lands on them down to their base. Beam ends and columns on a wall are
    /// concentrated loads on it, carried on down the walls under it. The levels are taken from the top down. The most
    /// along each wall or beam is kept (a uniform load as large as the largest part).
    /// </summary>
    public static class GravityLoadPath
    {
        /// <summary>How finely a wall is sampled along its length (ft).</summary>
        public const double Step = 0.25;
        /// <summary>How near a beam end or a column must be to what carries it (ft), as the building model finds column bases.</summary>
        public const double Bearing = 0.25;
        private const double Tol = 0.01;

        public static string Key(string wallId, string levelId) => wallId + "|" + levelId;

        /// <summary>The project's loads on a wall's top on a story: entered by hand, else the load path's (or null).</summary>
        public static LineLoad Effective(Building b, LoadSection s, string wallId, string levelId, out WallTopLoad computed)
        {
            computed = null;
            var manual = s?.WallTop(wallId, levelId);
            if (b == null || s == null) return manual;
            Run(b, s).TryGetValue(Key(wallId, levelId), out computed);
            return manual ?? computed?.Load;
        }

        /// <summary>The walls' top loads (by <see cref="Key"/>), the beams', the columns', and global remarks.</summary>
        public sealed class Result : Dictionary<string, WallTopLoad>
        {
            public Dictionary<string, BeamLoad> Beams { get; } = new Dictionary<string, BeamLoad>();
            public Dictionary<string, ColumnLoad> Columns { get; } = new Dictionary<string, ColumnLoad>();
            /// <summary>What reaches the foundation: the walls on the ground and the columns standing on it.</summary>
            public List<FoundationLoad> Foundation { get; } = new List<FoundationLoad>();
            public List<string> Notes { get; } = new List<string>();
            /// <summary>Each level's floors and roof, plate by plate: every square foot's load on a wall or beam, once.</summary>
            public List<AreaCheck> AreaChecks { get; } = new List<AreaCheck>();
            /// <summary>The same plates' loads as applied and where each kind acts (the roof's free body).</summary>
            public List<PlateLoad> PlateLoads { get; } = new List<PlateLoad>();
            /// <summary>
            /// The joists carrying what stands on a floor with no wall or beam under it (owner 2026-11-12), each its own free
            /// body: what is on it and its reactions. A level's joists are one member, the level's ID.
            /// </summary>
            public List<JoistLoad> Joists { get; } = new List<JoistLoad>();
            /// <summary>Every load handed to a floor system by others (owner 2026-11-30), level by level: the truss maker's list.</summary>
            public List<AllocatedLoad> Allocated { get; } = new List<AllocatedLoad>();
            /// <summary>
            /// Each wall standing on bare joists: what of its base the joists carry, along it from its start, and what they do not
            /// (past the last joist it crosses: not traced down).
            /// </summary>
            public Dictionary<string, (string levelId, LoadProfile carried, LoadProfile rest)> OnJoists { get; } = new Dictionary<string, (string, LoadProfile, LoadProfile)>();
            /// <summary>
            /// The building model's errors (<see cref="ModelChecks"/>): when there are any, nothing is calculated (owner: no loads
            /// without a valid model; a beam that cannot stand is not left out, the whole model is refused).
            /// </summary>
            public List<ModelIssue> ModelErrors { get; } = new List<ModelIssue>();
            public bool Calculated => ModelErrors.Count == 0;
            /// <summary>
            /// A sloped roof's statics (owner 2026-11-12; every sloped roof, 2026-11-15): every rafter, hip, valley, header, ridge beam,
            /// purlin and ceiling beam with its loads and reactions by kind (sets D, L, Lr, S, W); null for a flat roof.
            /// </summary>
            public RoofStatics Roof { get; set; }
            /// <summary>What the roof's members put on the walls, beams and columns as points (a hip's or valley's foot, a column under a rafter): the roof's free body.</summary>
            public List<ConcentratedLoad> RoofPoints { get; } = new List<ConcentratedLoad>();
        }

        /// <summary>The model's errors: what stops every calculation here.</summary>
        public static List<ModelIssue> ModelErrorsOf(Building b) =>
            b == null ? new List<ModelIssue>() : ModelChecks.Run(b).Where(i => i.Severity == Severity.Error).ToList();

        /// <summary>A bearing line on a level: a wall under it or a beam on it.</summary>
        private sealed class Line
        {
            public string Id;
            public Point2 Start, End;
            public WallDirection Dir;
            public bool IsBeam;
            public double Length => Dist(Start, End);
        }

        /// <summary>A concentrated load going down to what is under it.</summary>
        private sealed class Landing
        {
            public string Target;
            public Point2 Where;
            public PointLoad Load;
            public string From;
            public string Source;
        }

        /// <summary>A beam's direction: square to the plan when its ends are within <see cref="Bearing"/> of one line (drawn by hand).</summary>
        private static WallDirection DirOf(Point2 a, Point2 b) =>
            Dist(a, b) <= Bearing ? WallDirection.NotOrthogonal
            : Math.Abs(a.Y - b.Y) <= Bearing && Math.Abs(a.X - b.X) > Bearing ? WallDirection.WestEast
            : Math.Abs(a.X - b.X) <= Bearing && Math.Abs(a.Y - b.Y) > Bearing ? WallDirection.SouthNorth
            : WallDirection.NotOrthogonal;

        public static Result Run(Building b, LoadSection s) => Walk(b, s, null);

        /// <summary>
        /// The uplift pass: the same load path with the dead loads only (the floors' and roof's, the zones', the walls' own weight,
        /// and those entered by hand) and the wind on the roof (<paramref name="wind"/>, taken across each tributary strip of the
        /// roof and its eaves) as <see cref="GravityLoad.Wind"/>, carried down alike. Along each wall or beam the place with the
        /// most net uplift (0.6D + 0.6W, <see cref="GravityLoad.Net"/>) is kept, its dead and wind together.
        /// </summary>
        public static Result Uplift(Building b, LoadSection s, RoofWindCase wind)
        {
            s = s ?? new LoadSection();
            LineLoad DeadOnly(LineLoad x) => x == null ? null : new LineLoad { Dead = x.Dead };
            var dead = new LoadSection
            {
                WallDead = s.WallDead,
                Levels = s.Levels?.ToDictionary(k => k.Key, k => new AreaLoad { Dead = k.Value?.Dead ?? 0 }),
                Zones = s.Zones?.Select(z => new LoadZone { LevelId = z.LevelId, Name = z.Name, X0 = z.X0, Y0 = z.Y0, X1 = z.X1, Y1 = z.Y1, Load = new AreaLoad { Dead = z.Load?.Dead ?? 0 } }).ToList(),
                Uses = s.Uses?.Select(u => new AreaUse { Name = u.Name, Load = new AreaLoad { Dead = u.Load?.Dead ?? 0 } }).ToList(),
                AreaUses = s.AreaUses == null ? null : new Dictionary<string, string>(s.AreaUses),
                WallTops = s.WallTops?.ToDictionary(k => k.Key, k => k.Value?.ToDictionary(v => v.Key, v => DeadOnly(v.Value))),
            };
            return Walk(b, dead, wind ?? new RoofWindCase { Name = "no wind", PressureAt = (x, y) => 0 });
        }

        private static Result Walk(Building b, LoadSection s, RoofWindCase wind)
        {
            var result = new Result();
            if (b == null) return result;
            result.ModelErrors.AddRange(ModelErrorsOf(b));
            if (result.ModelErrors.Count > 0)
            {
                result.Notes.Add($"The building model has {result.ModelErrors.Count} error{(result.ModelErrors.Count == 1 ? "" : "s")}: nothing is calculated until " +
                                 $"{(result.ModelErrors.Count == 1 ? "it is" : "they are")} fixed in the Building Model. {result.ModelErrors[0].Message}");
                return result;
            }
            s = s ?? new LoadSection();
            // the most along a line: each kind's largest, or in the uplift pass the place with the most net uplift
            LineLoad Most(LineLoad x, LineLoad y) => wind == null ? LineLoad.Max(x, y) : LineLoad.MoreUplift(x, y);
            var levels = b.LevelsBottomUp.Where(l => l.Elevation > 0).OrderByDescending(l => l.Elevation).ToList();
            var roof = b.RoofLevel();
            ColumnLoad Col(string id) => result.Columns.TryGetValue(id, out var c) ? c : result.Columns[id] = new ColumnLoad { ColumnId = id };
            double Elev(string levelId) => b.Level(levelId)?.Elevation ?? 0;
            foreach (var c in b.Columns) Col(c.Id);
            // what lands on a floor's framing from above it (a roof brace in an attic, owner 2026-11-30), by the floor's level
            var ontoFloors = new Dictionary<string, List<(Point2 where, PointLoad load, string from)>>();

            foreach (var lv in levels)
            {
                // the framing's own weight on top of the dead load entered, everywhere on the level (owner 2026-11-12: FramingWeight)
                double framing = FramingWeight.PsfOn(b, lv);
                if (wind == null) foreach (var what in FramingWeight.StandIns(b, lv))
                        result.Notes.Add($"{lv.Name}: the {what}' own weight is not entered (Model defaults, the maker's psf): the sawn joists' ({FramingWeight.SawnPsfOn(b, lv):0.##} psf) stands in.");
                if (wind == null && FramingWeight.TrussesEstimated(b, lv))
                    result.Notes.Add($"{lv.Name}: the trusses' own weight is not entered (Model defaults, the maker's psf): weighed by their lumber, two {b.Defaults.TrussLumberSize} chords and 45° webs, {FramingWeight.TrussEstimatePsf(b):0.##} psf (H7a).");
                // a sloped roof's dead load is on its slope: 1 / cos θ of it on plan (owner 2026-11-12); Lr and S are on plan already
                double slope = FramingWeight.SlopeFactor(b, lv);
                AreaLoad Framed(AreaLoad q) => q == null || (framing <= 0 && slope == 1) ? q
                    : new AreaLoad { Dead = q.Dead * slope + framing, Live = q.Live, RoofLive = q.RoofLive, Snow = q.Snow, Wind = q.Wind };
                var area = Framed(s.Level(lv.Id) ?? new AreaLoad());
                var zones = s.ZonesOn(lv.Id).Select(z => framing <= 0 ? z : new LoadZone { LevelId = z.LevelId, Name = z.Name, X0 = z.X0, Y0 = z.Y0, X1 = z.X1, Y1 = z.Y1, Load = Framed(z.Load ?? new AreaLoad()) }).ToList();
                // a gable's or hip's ceiling (owner 2026-11-12): the roof level's diaphragm framing, its ceiling joists, loaded by the
                // Load Manager's ceiling entry and the joists' own weight
                var ceiling = s.Ceiling(lv.Id);
                double cjPsf = FramingWeight.CeilingPsfOn(b, lv);
                var plates = Plates(b, lv, roof, wind, ceiling == null ? null : new AreaLoad { Dead = ceiling.Dead + cjPsf, Live = ceiling.Live });
                if (wind == null && roof != null && lv.Id == roof.Id && b.Roof != null && b.Roof.IsSloped)
                {
                    bool framed = b.Diaphragms.Any(d => d.LevelId == lv.Id && d.Framing != null && d.Framing.Count > 0);
                    if (!b.Roof.HasCeilingJoists && ceiling != null)
                        result.Notes.Add($"{lv.Name}: the ceiling joists are turned off (a vault): the ceiling loads entered are not carried.");
                    else if (b.Roof.HasCeilingJoists && ceiling == null)
                        result.Notes.Add($"{lv.Name}: the ceiling under the roof is not entered (Loads > Edit loads, its dead load and the attic's live load): the ceiling joists carry nothing yet, NOT DESIGNED.");
                    else if (b.Roof.HasCeilingJoists && !framed)
                        result.Notes.Add($"{lv.Name}: the ceiling's loads are entered but its diaphragm has no framing areas: lay out the ceiling joists in the Building Model. Not carried.");
                }
                var bearing = b.Walls.Where(w => w.Direction != WallDirection.NotOrthogonal && b.LevelsAlong(w).Any(x => x.Id == lv.Id)).ToList();
                var beams = b.Beams.Where(m => m.LevelId == lv.Id).ToList();
                // a vaulted gable's ridge beam (owner 2026-11-12): a beam of the roof's along the ridge, the rafters' upper ends on it
                var ridgeBeam = roof != null && lv.Id == roof.Id ? b.RidgeBeam() : null;
                if (ridgeBeam != null) beams.Add(ridgeBeam);
                // the columns under this level: base below it, top at or above it
                var columns = b.Columns.Where(c => Elev(c.BaseLevelId) < lv.Elevation - Tol && Elev(c.TopLevelId) >= lv.Elevation - Tol).ToList();
                var lines = bearing.Select(w => new Line { Id = w.Id, Start = w.Start, End = w.End, Dir = w.Direction })
                                   .Concat(beams.Select(m => new Line { Id = m.Id, Start = m.Start, End = m.End, Dir = DirOf(m.Start, m.End), IsBeam = true })).ToList();
                var landings = new List<Landing>();
                // points on the bare framing: where, the load, the member, what to mark when the joists carry it, the note if not
                var onFraming = new List<(Point2 where, PointLoad load, string from, Action carried, string lost)>();

                // what carries a point at this level: a wall under it, a column under it, else a beam it lands on partway
                // along, else a beam whose end is there (the load goes straight to that beam's support: a header hung at a
                // trimmer's end)
                string SupportOf(Point2 at, string exceptBeam, string exceptColumn)
                {
                    var w = bearing.FirstOrDefault(x => DistanceToSegment(at, x.Start, x.End) <= Bearing);
                    if (w != null) return w.Id;
                    var c = columns.FirstOrDefault(x => x.Id != exceptColumn && Dist(x.At, at) <= Bearing);
                    if (c != null) return c.Id;
                    return beams.FirstOrDefault(x => x.Id != exceptBeam && DistanceToSegment(at, x.Start, x.End) <= Bearing && Dist(at, x.Start) > Bearing && Dist(at, x.End) > Bearing)?.Id
                        ?? beams.FirstOrDefault(x => x.Id != exceptBeam && (Dist(at, x.Start) <= Bearing || Dist(at, x.End) <= Bearing))?.Id;
                }

                // (a) the columns standing on this level put what they carry on what is under them
                foreach (var c in b.Columns.Where(c => c.BaseLevelId == lv.Id))
                {
                    var cl = Col(c.Id);
                    cl.BaseOn = SupportOf(c.At, null, c.Id);
                    // on the bare framing: the joists carry it, (a3)
                    if (cl.BaseOn == null) onFraming.Add((c.At, cl.Load, c.Id, () => cl.BaseOn = lv.Id, $"{c.Id} stands on nothing drawn at {lv.Name}: what it carries is not traced down."));
                    else if (!cl.Load.IsEmpty) landings.Add(new Landing { Target = cl.BaseOn, Where = c.At, Load = cl.Load, From = c.Id, Source = c.Id });
                }

                // (a2) the concentrated loads in the walls standing on this level go down to one support each: the nearest wall or
                // beam under that wall on its line, else whatever is under the point (a cross wall, a column, a beam)
                foreach (var a in b.Walls.Where(a => a.BaseLevelId == lv.Id))
                {
                    var aUp = b.LevelsAlong(a).FirstOrDefault();
                    if (aUp == null || !result.TryGetValue(Key(a.Id, aUp.Id), out var ar)) continue;
                    var onLine = lines.Where(l => { var o = OverlapAlong(l, a.Start, a.End, a.Direction); return o.b - o.a > Tol; }).ToList();
                    foreach (var p in ar.Points)
                    {
                        var to = onLine.Where(l => DistanceToSegment(p.Where, l.Start, l.End) <= Bearing)
                                       .OrderBy(l => DistanceToSegment(p.Where, l.Start, l.End)).ThenBy(l => l.IsBeam).ThenBy(l => l.Id).FirstOrDefault()?.Id
                                 ?? SupportOf(p.Where, null, null);
                        p.Onto = to;
                        var post = p;
                        if (to == null) onFraming.Add((p.Where, p.Load, a.Id, () => post.Onto = lv.Id, $"{p.From} on {a.Id} at ({p.Where.X:0.##}, {p.Where.Y:0.##}): nothing drawn under it at {lv.Name}, not traced down."));
                        else landings.Add(new Landing { Target = to, Where = p.Where, Load = p.Load, From = Via(p.From, a.Id), Source = a.Id });
                    }
                }

                if (ontoFloors.TryGetValue(lv.Id, out var fromAbove))
                {
                    foreach (var (where, load, from) in fromAbove)
                        onFraming.Add((where, load, from, () => { }, $"{from} lands on the {lv.Name} framing at ({where.X:0.##}, {where.Y:0.##}) with no joist or truss under it: not traced down."));
                    ontoFloors.Remove(lv.Id);
                }
                // (a3) what stands on the floor's framing with no wall or beam under it (owner 2026-11-12)
                Joisted(b, s, lv, result, landings, onFraming);

                // (a4) a sectioned roof (hips, valleys, wings, dormers; owner 2026-11-12): its own statics, rafter by rafter
                var roofProfiles = new Dictionary<string, LoadProfile>();
                if (roof != null && lv.Id == roof.Id && RoofFrame.IsSectioned(b))
                {
                    SectionedRoof(b, s, lv, wind, lines, landings, roofProfiles, result, ontoFloors);
                    // the braces landing on this level's own attic floor (its ceiling joists or trusses at the plates)
                    if (ontoFloors.TryGetValue(lv.Id, out var onAttic))
                    {
                        ontoFloors.Remove(lv.Id);
                        Joisted(b, s, lv, result, landings, onAttic.Select(x => (x.where, x.load, x.from, (Action)(() => { }), $"{x.from} lands on the {lv.Name} attic floor at ({x.where.X:0.##}, {x.where.Y:0.##}) with no joist or truss under it: not traced down.")).ToList(),
                                Joists.CeilingOf(b, lv));
                    }
                }

                // (b) the beams. What holds each up (SupportsOf: walls and columns anywhere along it, a beam at an end) decides
                // the order: a beam framing into a girder is solved before the girder, and its reaction is a point load on it.
                // Beams that bear on each other round a loop (reciprocal framing) are solved together (SolveBeams).
                var supports = beams.ToDictionary(m => m.Id, m => SupportsOf(m, bearing, columns, beams));
                var ends = supports.ToDictionary(k => k.Key, k => k.Value.Select(x => x.On).Where(x => x != null).ToList());
                var order = new List<Beam>();
                var left = beams.ToList();
                while (left.Count > 0)
                {
                    var ready = left.Where(m => !left.Any(o => o.Id != m.Id && ends[o.Id].Contains(m.Id))).ToList();
                    if (ready.Count == 0) ready = left.ToList(); // a loop: solved together below, in any order
                    order.AddRange(ready);
                    left.RemoveAll(ready.Contains);
                }
                // a beam carries another when that one's ends lead to it, directly or through others: it takes none of the
                // floor off what it carries (a girder off its beams, a trimmer off its headers)
                bool Carries(Line by, Line w)
                {
                    if (!by.IsBeam || !w.IsBeam || by.Id == w.Id || !ends.ContainsKey(w.Id)) return false;
                    var seen = new HashSet<string>();
                    var next = new Stack<string>(new[] { w.Id });
                    while (next.Count > 0)
                        if (ends.TryGetValue(next.Pop(), out var e))
                            foreach (var on in e)
                            {
                                if (on == by.Id) return true;
                                if (seen.Add(on)) next.Push(on);
                            }
                    return false;
                }
                // every bearing line's share of the floor or roof, beams and walls (used in (b) and (c))
                // each framing area its use's loads (a balcony, a corridor), else the level's; a zone over it still wins (owner 2026-11-10)
                AreaLoad UseOf(FramingArea fa) => Framed(s.UseOf(fa)?.Load);
                var shares = Tributaries(lines.Where(l => l.Dir != WallDirection.NotOrthogonal).ToList(), plates, area, UseOf, zones, Most, Carries, out var accounts, out var plateLoads);
                foreach (var ac in accounts)
                {
                    ac.LevelId = lv.Id;
                    if (!ac.Ok) result.Notes.Add($"{lv.Name}: {ac}. Draw the wall or beam that carries it.");
                }
                result.AreaChecks.AddRange(accounts);
                foreach (var pl in plateLoads) pl.LevelId = lv.Id;
                result.PlateLoads.AddRange(plateLoads);
                var fixedPoints = new Dictionary<string, List<ConcentratedLoad>>();
                foreach (var m in order)
                {
                    var me = lines.First(l => l.IsBeam && l.Id == m.Id);
                    // a steel beam (owner 2026-11-23: past the longest span, or the engineer's; SteelBeams): its statics solved as any beam's,
                    // its own weight the starter ModelDefaults.SteelBeamPlf (30 plf) until a steel design module sizes it (TODO, ROADMAP)
                    string steel = SteelBeams.Why(b, m, supports[m.Id].Select(x => x.At));
                    var r = new BeamLoad { BeamId = m.Id, LevelId = lv.Id, Span = me.Length, OwnPlf = steel != null ? SteelBeams.WeightPlf(b) : FramingWeight.BeamPlf(b, m), Steel = steel };
                    if (steel != null) r.Notes.Add($"Steel, the engineer's design ({steel}): NOT DESIGNED here; its own weight the {SteelBeams.WeightPlf(b):0.#} plf starter (Model defaults).");
                    result.Beams[m.Id] = r;
                    if (me.Dir == WallDirection.NotOrthogonal) r.Notes.Add("Not square to the plan: the floor or roof on it is not found (only what stands or lands on it).");
                    else
                    {
                        var (lo, hi, edge, load, met, span, beamProfile) = shares[me];
                        if (roofProfiles.TryGetValue(m.Id, out var rpb))
                        {
                            beamProfile = (beamProfile == null || beamProfile.IsEmpty ? (load == null || load.IsEmpty ? new LoadProfile() : LoadProfile.Uniform(0, me.Length, load)) : beamProfile).Plus(rpb);
                            load = beamProfile.Most(Most);
                        }
                        r.TributaryMax = hi; r.TributaryMin = lo; r.FramingSpan = span;
                        r.FromLevel = load;
                        r.FromLevelProfile = beamProfile;
                        r.Zones.AddRange(met);
                        if (edge > Bearing) r.Notes.Add($"No wall or beam found past it on one side: the framing to the edge ({edge:0.##} ft) is all on this beam.");
                    }
                    // walls standing on it (their concentrated loads came as landings, above)
                    foreach (var a in b.Walls.Where(a => a.BaseLevelId == lv.Id))
                    {
                        var (o0, o1) = OverlapAlong(me, a.Start, a.End, a.Direction);
                        if (o1 - o0 <= Tol) continue;
                        var aUp = b.LevelsAlong(a).FirstOrDefault();
                        if (aUp == null || !result.TryGetValue(Key(a.Id, aUp.Id), out var ar)) continue;
                        // its profile along the beam where they overlap, with its own weight there (as onto a wall under
                        // it): one part-length load a step, so the beam takes what the wall's base gives, place by place
                        double la = Dist(a.Start, a.End);
                        var wa = a;
                        var part = ar.Profile.Moved(x => Along(me, la < 1e-9 ? wa.Start : new Point2(wa.Start.X + (wa.End.X - wa.Start.X) * x / la, wa.Start.Y + (wa.End.Y - wa.Start.Y) * x / la)), o0, o1)
                                     .Plus(LoadProfile.Uniform(o0, o1, new LineLoad { Dead = s.WallDead * (b.WallTopAt(a, aUp) - b.WallBaseAt(a, lv)) }));
                        foreach (var st in part.Steps)
                            r.Partials.Add(new PartialLoad { From = a.Id, A = st.A, B = st.B, Load = st.Load });
                    }
                    // the columns and the walls' posts landing on it (the beams' ends come in the solve below)
                    fixedPoints[m.Id] = landings.Where(g => g.Target == m.Id)
                        .Select(g => new ConcentratedLoad { Where = g.Where, At = Along(me, g.Where), Load = g.Load, From = g.From, Source = g.Source }).ToList();
                    r.Supports.AddRange(supports[m.Id]);
                }
                SolveBeams(order, lines, result.Beams, fixedPoints, lv, result.Notes);
                foreach (var m in order)
                {
                    var r = result.Beams[m.Id];
                    if (!r.Stands)
                    {
                        r.Notes.Add(r.Supports.Count == 0
                            ? "Nothing drawn under it (no wall, column or beam): it cannot stand, and its load is not traced down."
                            : $"Only one support ({r.Supports[0].On ?? "nothing drawn"} at its {r.Supports[0].Name}): it cannot stand (a cantilever needs a second support behind it), and its load is not traced down. Draw what holds it up.");
                        continue;
                    }
                    double first = r.Supports.Min(x => x.At), last = r.Supports.Max(x => x.At);
                    if (first > Bearing) r.Notes.Add($"Its start runs {first:0.##} ft past its first support: a cantilever (an overhang).");
                    if (r.Span - last > Bearing) r.Notes.Add($"Its end runs {r.Span - last:0.##} ft past its last support: a cantilever (an overhang).");
                    foreach (var x in r.Supports)
                    {
                        if (x.On == null) { r.Notes.Add($"Nothing drawn under its {x.Name} ({x.Where.X:0.##}, {x.Where.Y:0.##}): its reaction is not traced down."); continue; }
                        var up = Lifts(x.Reaction);
                        if (up != null) r.Notes.Add($"It pulls up on {x.On} at its {x.Name} ({up}): hold it down there.");
                        if (!IsNil(x.Reaction)) landings.Add(new Landing { Target = x.On, Where = x.Where, Load = x.Reaction, From = m.Id, Source = m.Id });
                    }
                }

                // (c) the walls
                foreach (var w in bearing)
                {
                    var me = lines.First(l => !l.IsBeam && l.Id == w.Id);
                    var r = new WallTopLoad { WallId = w.Id, LevelId = lv.Id };
                    var (lo, hi, edge, load, met, span, levelProfile) = shares[me];
                    double len = me.Length;
                    if (roofProfiles.TryGetValue(w.Id, out var rpw))
                    {
                        levelProfile = (levelProfile ?? new LoadProfile()).Plus(rpw);
                        load = levelProfile.Most(Most);
                    }
                    r.FromLevelProfile = levelProfile;
                    var aboveProfile = new LoadProfile();
                    r.TributaryMax = hi;
                    r.FramingSpan = span;
                    r.TributaryMin = lo;
                    r.FromLevel = load;
                    r.Zones.AddRange(met);
                    if (edge > Bearing)
                        r.Notes.Add($"No wall or beam found past it on one side: the framing to the edge of the {(lv == roof ? "roof" : "floor")} ({edge:0.##} ft past any eave) is all on this wall — a cantilever, or a support not drawn.");

                    // what stands on it: the same wall going on up, or walls whose base is this level on its line
                    var up = b.LevelsAlong(w).Where(x => x.Elevation > lv.Elevation).OrderBy(x => x.Elevation).FirstOrDefault();
                    if (up != null)
                    {
                        if (result.TryGetValue(Key(w.Id, up.Id), out var cont))
                        {
                            // its studs run on through this floor: the story above from where this one stops (the deck's
                            // underside, BuildingModel docs/HEIGHTS-RULES.md H1), not from the deck's top
                            double through = b.WallTopAt(w, up) - b.WallTopAt(w, lv);
                            r.FromAbove = cont.Load + new LineLoad { Dead = s.WallDead * through };
                            aboveProfile = cont.Profile.Plus(LoadProfile.Uniform(0, len, new LineLoad { Dead = s.WallDead * through }));
                            r.Points.AddRange(cont.Points.Select(p => new ConcentratedLoad { Where = p.Where, Load = p.Load, From = p.From }));
                        }
                        r.Above.Add(w.Id + " (its story above)");
                    }
                    else
                    {
                        foreach (var a in b.Walls.Where(a => a.BaseLevelId == lv.Id && a.Id != w.Id && Overlap(a, w) > Tol))
                        {
                            var aUp = b.LevelsAlong(a).FirstOrDefault();
                            if (aUp == null || !result.TryGetValue(Key(a.Id, aUp.Id), out var ar)) continue;
                            r.FromAbove = Most(r.Above.Count == 0 ? null : r.FromAbove, ar.Load + new LineLoad { Dead = s.WallDead * (b.WallTopAt(a, aUp) - b.WallBaseAt(a, lv)) });
                            // its profile, onto this wall where they overlap, with its own weight there
                            var (o0, o1) = OverlapAlong(me, a.Start, a.End, a.Direction);
                            double la = Dist(a.Start, a.End);
                            var wa = a;
                            var part = ar.Profile.Moved(x => Along(me, la < 1e-9 ? wa.Start : new Point2(wa.Start.X + (wa.End.X - wa.Start.X) * x / la, wa.Start.Y + (wa.End.Y - wa.Start.Y) * x / la)), o0, o1)
                                         .Plus(LoadProfile.Uniform(o0, o1, new LineLoad { Dead = s.WallDead * (b.WallTopAt(a, aUp) - b.WallBaseAt(a, lv)) }));
                            aboveProfile = aboveProfile.Combine(part, Most);
                            r.AboveParts[a.Id] = part;
                            r.Above.Add(a.Id);
                        }
                    }
                    foreach (var g in landings.Where(g => g.Target == w.Id))
                    {
                        var here = new ConcentratedLoad { Where = g.Where, Load = g.Load, From = g.From, Source = g.Source };
                        r.Points.Add(here);
                        r.Here.Add(here);
                    }
                    foreach (var p in r.Points) p.At = Along(me, p.Where);
                    r.Computed = r.FromLevel + r.FromAbove;
                    // a load entered by hand replaces the computed one, here and in everything under the wall
                    var entered = s.WallTop(w.Id, lv.Id);
                    r.Entered = entered != null;
                    r.Load = entered != null ? entered + new LineLoad { Wind = r.Computed.Wind } : r.Computed;
                    r.FromAboveProfile = aboveProfile;
                    r.Profile = entered != null ? LoadProfile.Uniform(0, len, r.Load) : levelProfile.Plus(aboveProfile);
                    result[Key(w.Id, lv.Id)] = r;
                }

                // (d) beam ends and columns landing on a column under this level
                foreach (var g in landings.Where(g => columns.Any(c => c.Id == g.Target)))
                {
                    var cl = Col(g.Target);
                    cl.Load = cl.Load + g.Load;
                    cl.From.Add($"{g.From} at {lv.Name}");
                    cl.Landings.Add(new ColumnLanding { LevelId = lv.Id, From = g.From, Load = g.Load, Source = g.Source });
                }

                // walls standing on this level with no wall or beam under them
                foreach (var a in b.Walls.Where(a => a.BaseLevelId == lv.Id && !result.OnJoists.ContainsKey(a.Id)))
                    if (!bearing.Any(w => w.Id != a.Id && Overlap(a, w) > Tol) &&
                        !lines.Any(l => l.IsBeam && OverlapAlong(l, a.Start, a.End, a.Direction).b - OverlapAlong(l, a.Start, a.End, a.Direction).a > Tol))
                        result.Notes.Add($"{a.Id} stands on the {lv.Name} framing, not on a wall or beam: its load is not traced down (the floor carries it).");
            }
            foreach (var kv in ontoFloors)
                foreach (var (where, load, from) in kv.Value)
                    result.Notes.Add($"{from} lands on the {b.Level(kv.Key)?.Name} framing at ({where.X:0.##}, {where.Y:0.##}): that level is not framed here, not traced down.");
            foreach (var c in b.Columns.Where(c => Elev(c.BaseLevelId) <= Tol)) Col(c.Id).BaseOn = "the foundation";

            // what reaches the foundation: each wall standing on the ground (its top load and its bottom story's weight, and
            // the posts in it), each column standing on it
            foreach (var w in b.Walls.Where(w => Elev(w.BaseLevelId) <= Tol && w.Direction != WallDirection.NotOrthogonal))
            {
                var first = b.LevelsAlong(w).FirstOrDefault();
                if (first == null) continue;
                result.TryGetValue(Key(w.Id, first.Id), out var top);
                double own = s.WallDead * (b.WallTopAt(w, first) - b.WallBaseAt(w, b.Level(w.BaseLevelId) ?? b.Ground));   // its bottom story: to the deck's underside (HEIGHTS-RULES H1)
                result.Foundation.Add(new FoundationLoad
                {
                    Id = w.Id, IsWall = true, Length = Dist(w.Start, w.End), Where = w.Start,
                    Line = (top?.Load ?? new LineLoad()) + new LineLoad { Dead = own },
                    Points = top?.Points.ToList() ?? new List<ConcentratedLoad>(),
                    Profile = (top?.Profile ?? new LoadProfile()).Plus(LoadProfile.Uniform(0, Dist(w.Start, w.End), new LineLoad { Dead = own })),
                });
            }
            foreach (var c in b.Columns.Where(c => Elev(c.BaseLevelId) <= Tol))
                result.Foundation.Add(new FoundationLoad { Id = c.Id, Where = c.At, Point = Col(c.Id).Load });
            return result;
        }

        /// <summary>
        /// A sectioned roof's load path (owner 2026-11-12: hips, valleys, wings, dormers): no plate across a ridge but its own
        /// statics (<see cref="RoofStatics"/>): each rafter its strip of the roof (the dead load on its own face's slope, 1 / cos θ,
        /// with the framing's weight; Lr and S on plan; the zones' where they are; the uplift pass's wind where it acts), the
        /// commons on the ridge beam (owner 2026-11-15: a girder, never a pair), the jacks on the hips and valleys, the hips on the ridge beam, the braces on what they land on, a dormer on the roof
        /// under it, all of it passed down. A rafter landing on a wall or beam is a step its strip's width along it (in its
        /// profile); a hip's or valley's foot, and whatever lands on a column, a point (a landing, the roof's ID its source). Each
        /// face a plate load (its resultant for the roof's free body), and one account of the roof: applied against carried.
        /// </summary>
        private static void SectionedRoof(Building b, LoadSection s, Level lv, RoofWindCase wind, List<Line> lines,
                                          List<Landing> landings, Dictionary<string, LoadProfile> profiles, Result result,
                                          Dictionary<string, List<(Point2 where, PointLoad load, string from)>> ontoFloors)
        {
            var frame = RoofFrame.Of(b);
            if (frame.NotLaidOut != null) { result.Notes.Add($"{lv.Name}: the roof's framing is not laid out ({frame.NotLaidOut}): its loads are not traced down."); return; }
            var st = RoofStatics.Of(b, lv, frame);
            var psfAt = SectionedRoofPsf(b, s, lv, new[] { wind });
            st.DormerWallWeights(s?.WallDead ?? 0);   // the dormers' walls' own weight (owner 2026-11-14)
            st.Solve(5, m => RoofStatics.AreaLoads(m, 5, psfAt));
            result.Roof = st;
            foreach (var n in st.Notes) result.Notes.Add($"{lv.Name}, the roof: {n}");
            PointLoad Of(double[] p) => new PointLoad { Dead = p[0], Live = p[1], RoofLive = p[2], Snow = p[3], Wind = p[4] };
            string NameOf(string id) => st.Members.FirstOrDefault(m => m.Id == id) is RoofMember rm ? $"{rm.Kind} {rm.Id}" : id;
            var carried = new PointLoad();
            foreach (var g in st.Landings)
            {
                var load = Of(g.P);
                carried = carried + load;
                if (g.Kind == RoofTargetKind.Floor)
                {
                    // a brace's foot on an attic's floor (owner 2026-11-30): a point on that floor's joist or truss, at its level's turn
                    string floorLevel = b.Diaphragms.FirstOrDefault(x => x.Id == g.On)?.LevelId;
                    if (floorLevel == null) { result.Notes.Add($"{NameOf(g.From)}: its brace lands on the floor {g.On}, which the load path does not frame: not traced down."); continue; }
                    if (!ontoFloors.TryGetValue(floorLevel, out var list)) ontoFloors[floorLevel] = list = new List<(Point2, PointLoad, string)>();
                    list.Add((g.Where, load, NameOf(g.From)));
                    result.RoofPoints.Add(new ConcentratedLoad { Where = g.Where, Load = load, From = NameOf(g.From), Source = floorLevel == lv.Id ? AtticOf(lv.Id) : floorLevel });
                    continue;
                }
                var line = g.Kind == RoofTargetKind.Column ? null : lines.FirstOrDefault(l => l.Id == g.On);
                if (line != null && g.Width > Tol && line.Length > Tol)
                {
                    // its strip's width along the wall or beam, centred on the rafter, kept on it
                    double len = line.Length, c = Along(line, g.Where), w = Math.Min(g.Width, len), a = c - w / 2, e = c + w / 2;
                    if (a < 0) { e -= a; a = 0; }
                    if (e > len) { a -= e - len; e = len; }
                    a = Math.Max(0, a);
                    var plf = load.Times(1 / (e - a));
                    var step = LoadProfile.Uniform(a, e, new LineLoad { Dead = plf.Dead, Live = plf.Live, RoofLive = plf.RoofLive, Snow = plf.Snow, Wind = plf.Wind });
                    profiles[g.On] = profiles.TryGetValue(g.On, out var had) ? had.Plus(step) : step;
                }
                else
                {
                    landings.Add(new Landing { Target = g.On, Where = g.Where, Load = load, From = NameOf(g.From), Source = lv.Id });
                    result.RoofPoints.Add(new ConcentratedLoad { Where = g.Where, Load = load, From = NameOf(g.From), Source = g.On });
                }
            }
            GableWeights(b, s, lv, lines, profiles, result);
            // each face's loads as applied, where they act (the roof's free body), and the roof's account
            var applied = new PointLoad();
            foreach (var f in st.Applied().GroupBy(x => x.face))
            {
                var pl = new PlateLoad { LevelId = lv.Id, Framing = f.Key.Name, Area = f.Key.Area };
                foreach (var (_, at, p) in f)
                {
                    var t = Of(p);
                    pl.Total = pl.Total + t; pl.MomentX = pl.MomentX + t.Times(at.X); pl.MomentY = pl.MomentY + t.Times(at.Y);
                }
                applied = applied + pl.Total;
                result.PlateLoads.Add(pl);
            }
            double off = 0;
            foreach (var t in new[] { LoadType.Dead, LoadType.Live, LoadType.RoofLive, LoadType.Snow, LoadType.Wind })
            {
                double ap = applied.Of(t), ca = carried.Of(t);
                if (Math.Abs(ap) > 1e-9 && Math.Abs((ap - ca) / ap) > Math.Abs(off)) off = (ap - ca) / ap;
            }
            var ac = new AreaCheck { LevelId = lv.Id, Framing = "rafters, hips and valleys", Area = frame.Faces.Sum(x => x.Area), Applied = applied, Carried = carried, Off = off };
            if (!ac.Ok) result.Notes.Add($"{lv.Name}: {ac}. Draw the wall or beam that carries it.");
            result.AreaChecks.Add(ac);
        }

        /// <summary>
        /// Every gable end's own weight (owner 2026-11-21: a gable on a beam is the beam's load, sized with it): the wall's dead
        /// load (psf) over the gable's area, from its plate up to the roof (the wall as built, its <c>Gable</c>), on the wall or
        /// beam it stands on, stud bay by stud bay (each stud's share at its bay's mean height).
        /// </summary>
        private static void GableWeights(Building b, LoadSection s, Level lv, List<Line> lines, Dictionary<string, LoadProfile> profiles, Result result)
        {
            if (!(s?.WallDead > 0)) return;
            double bay = (b.Defaults?.StudSpacing > 0 ? b.Defaults.StudSpacing : 16) / 12;
            double lost = 0;
            foreach (var wb in Framed.Of(b).Built?.Walls ?? new List<BuildingModel.Framing.WallBuild>())
            {
                var g = wb.Gable;
                if (g == null || g.Count < 2) continue;
                var line = lines.FirstOrDefault(l => l.Id == wb.Id);
                double weight = 0;
                LoadProfile prof = null;
                for (int k = 1; k < g.Count; k++)
                {
                    double a0 = line == null ? 0 : Along(line, g[k - 1].P), a1 = line == null ? Math.Sqrt(Math.Pow(g[k].P.X - g[k - 1].P.X, 2) + Math.Pow(g[k].P.Y - g[k - 1].P.Y, 2)) : Along(line, g[k].P);
                    double h0 = Math.Max(0, g[k - 1].Z - g[k - 1].Lo), h1 = Math.Max(0, g[k].Z - g[k].Lo), run = Math.Abs(a1 - a0);
                    if (run < 1e-9 || h0 + h1 <= 1e-9) continue;
                    int n = Math.Max(1, (int)Math.Ceiling(run / bay - 1e-9));
                    for (int i = 0; i < n; i++)
                    {
                        double t0 = (double)i / n, t1 = (double)(i + 1) / n, h = h0 + (h1 - h0) * (t0 + t1) / 2;
                        double u0 = a0 + (a1 - a0) * t0, u1 = a0 + (a1 - a0) * t1;
                        weight += s.WallDead * h * Math.Abs(u1 - u0);
                        var step = LoadProfile.Uniform(Math.Min(u0, u1), Math.Max(u0, u1), new LineLoad { Dead = s.WallDead * h });
                        prof = prof == null ? step : prof.Plus(step);
                    }
                }
                if (prof == null) continue;
                if (line == null) { lost += weight; continue; }
                profiles[wb.Id] = profiles.TryGetValue(wb.Id, out var had) ? had.Plus(prof) : prof;
            }
            if (lost > 0.5) result.Notes.Add($"{lv.Name}: the gable ends: {lost:N0} lb of their weight stands on no wall or beam of the load path: not traced down.");
        }

        /// <summary>
        /// A sectioned roof's loads (psf on plan) at a point of a rafter's strip, as the load path takes them: D (the level's, or
        /// the zones' over it, the most of each kind, on its face's slope, 1 / cos θ, with the framing's weight), L, Lr, S, then
        /// each wind case's pressure there (+ down; a null case: 0). The one rule for the load path and the rafters' design.
        /// </summary>
        public static Func<RoofRafter, Point2, IReadOnlyList<double>> SectionedRoofPsf(Building b, LoadSection s, Level lv, IList<RoofWindCase> winds)
        {
            s = s ?? new LoadSection();
            var raw = s.Level(lv.Id) ?? new AreaLoad();
            var zones = s.ZonesOn(lv.Id).Where(z => z.Load != null).ToList();
            // the framing's weight per sq ft of slope (the main pitch's factor out): on each face at its own slope
            double perSlope = FramingWeight.SawnPsfOn(b, lv) / FramingWeight.SlopeFactor(b, lv);
            winds = winds ?? new RoofWindCase[0];
            return (r, p) =>
            {
                var cover = zones.Where(z => z.X0 + Tol < p.X && p.X < z.X1 - Tol && z.Y0 + Tol < p.Y && p.Y < z.Y1 - Tol).ToList();
                var q = cover.Count == 0 ? raw : new AreaLoad { Dead = cover.Max(z => z.Load.Dead), Live = cover.Max(z => z.Load.Live), RoofLive = cover.Max(z => z.Load.RoofLive), Snow = cover.Max(z => z.Load.Snow) };
                double k = 1 / Math.Cos(r.SlopeDeg * Math.PI / 180);
                var v = new double[4 + winds.Count];
                v[0] = (q.Dead + perSlope) * k; v[1] = q.Live; v[2] = q.RoofLive; v[3] = q.Snow;
                for (int i = 0; i < winds.Count; i++) v[4 + i] = winds[i]?.PressureAt?.Invoke(p.X, p.Y) ?? 0;
                return v;
            };
        }

        /// <summary>
        /// What stands on a level's framing with no wall or beam under it goes onto its joists (owner 2026-11-12): a wall running
        /// across them is a point on each joist it crosses, its line (its base, with its story's weight) shared between two
        /// joists side by side by the lever rule (the plf to lb; the points add up to the line and keep its moment); a column,
        /// or a wall's post, on the joist under it, else the two either side of it. A wall along them needs a beam (the model's
        /// <c>WallNeedsBeam</c>). Each joist with a load is solved by its own statics, continuous with EI constant over three
        /// supports or more (<see cref="BeamStatics"/>, as the beams), and its reactions land on its walls, beams and columns
        /// (<paramref name="landings"/>, from the level's joists: the level's ID).
        /// </summary>
        /// <summary>The free bodies' name for the attic floor's joists or trusses at a sloped roof's own level (the level's ID is the roof's).</summary>
        public static string AtticOf(string levelId) => levelId + " attic";

        private static void Joisted(Building b, LoadSection s, Level lv, Result result, List<Landing> landings,
                                    List<(Point2 where, PointLoad load, string from, Action carried, string lost)> points,
                                    List<Joist> attic = null)
        {
            // the walls standing here: their base where no wall or beam is under them on their line
            var walls = new List<(Wall a, LoadProfile bare)>();
            foreach (var a in b.Walls.Where(a => attic == null && a.BaseLevelId == lv.Id && a.Direction != WallDirection.NotOrthogonal))
            {
                var aUp = b.LevelsAlong(a).FirstOrDefault();
                if (aUp == null || !result.TryGetValue(Key(a.Id, aUp.Id), out var ar)) continue;
                double la = Dist(a.Start, a.End);
                var baseLoad = ar.Profile.Plus(LoadProfile.Uniform(0, la, new LineLoad { Dead = s.WallDead * (b.WallTopAt(a, aUp) - b.WallBaseAt(a, lv)) }));
                var bare = new LoadProfile();
                double at = 0;
                foreach (var (_, u0, u1) in FreeBody.Under(b, a).OrderBy(u => u.a))
                {
                    if (u0 > at + 1e-6) bare = bare.Plus(baseLoad.Moved(x => x, at, u0));
                    at = Math.Max(at, u1);
                }
                if (at < la - 1e-6) bare = bare.Plus(baseLoad.Moved(x => x, at, la));
                if (!bare.IsEmpty) walls.Add((a, bare));
            }
            var pts = points.Where(p => p.load != null && !p.load.IsEmpty).ToList();
            foreach (var p in points.Where(p => p.load == null || p.load.IsEmpty)) p.carried();
            if (walls.Count == 0 && pts.Count == 0) return;

            // the attic's floor under a sloped roof (its ceiling joists or trusses) for what the roof's braces put on it; else the level's
            var joists = attic ?? Joists.Of(b, lv);
            string member = attic != null ? AtticOf(lv.Id) : lv.Id;
            // the widest spacing on the level: floor trusses at their own (HEIGHTS-RULES H7)
            double sp = joists.Any(j => j.Kind == JoistKind.Trusses) ? Math.Max(Joists.SpacingOf(b, lv), Joists.TrussSpacingOf(b)) : Joists.SpacingOf(b, lv);
            var loads = joists.Select(j => new JoistLoad { LevelId = lv.Id, AreaId = j.AreaId, Start = j.Start, End = j.End, Length = j.Length, ByOthers = j.ByOthers, Member = member }).ToList();
            // every wall under the floor is a line of its own beside the joists running its way (no joist lies on a wall: owner
            // 2026-11-16): what stands between it and the joist next to it is shared by the lever rule, its share straight onto
            // the wall. Index −(k + 1) is the wall k.
            var under = BeamSupports.WallsUnder(b, lv).Select(w => (w, alongX: w.Direction == WallDirection.WestEast, line: w.Direction == WallDirection.WestEast ? w.Start.Y : w.Start.X,
                                                                  lo: w.Direction == WallDirection.WestEast ? Math.Min(w.Start.X, w.End.X) : Math.Min(w.Start.Y, w.End.Y),
                                                                  hi: w.Direction == WallDirection.WestEast ? Math.Max(w.Start.X, w.End.X) : Math.Max(w.Start.Y, w.End.Y))).ToList();
            double AlongJ(Joist j, Point2 q) => j.AlongX ? q.X - j.Start.X : q.Y - j.Start.Y;
            void On(int i, Point2 where, PointLoad load, string from)
            {
                if (i < 0)
                {
                    var w = under[-i - 1];
                    landings.Add(new Landing { Target = w.w.Id, Where = w.alongX ? new Point2(where.X, w.line) : new Point2(w.line, where.Y), Load = load, From = from, Source = member });
                    return;
                }
                var j = joists[i];
                var q = j.AlongX ? new Point2(where.X, j.Line) : new Point2(j.Line, where.Y);
                double u = Math.Max(0, Math.Min(j.Length, AlongJ(j, q)));
                // a wall's two shares at one joist (from the gap each side of it) are one load
                var same = loads[i].Points.FirstOrDefault(x => x.From == from && Math.Abs(x.At - u) < 1e-6);
                if (same != null) { same.Load = same.Load + load; return; }
                loads[i].Points.Add(new JoistPoint { Where = q, At = u, Load = load, From = from });
            }
            // a floor system by others (trusses, I-joists): what lands on it is listed for its maker (owner 2026-11-30)
            void Allocate(int i, Point2 where, PointLoad load, string from)
            {
                if (i < 0 || !joists[i].ByOthers) return;
                var j = joists[i];
                var q = j.AlongX ? new Point2(where.X, j.Line) : new Point2(j.Line, where.Y);
                result.Allocated.Add(new AllocatedLoad { LevelId = lv.Id, AreaId = j.AreaId, From = from, Start = q, End = q, Total = load });
            }
            LineLoad Part(LineLoad w, double k) => new LineLoad { Dead = w.Dead * k, Live = w.Live * k, RoofLive = w.RoofLive * k, Snow = w.Snow * k, Wind = w.Wind * k };
            void LineOn(int i, Point2 p0, Point2 p1, LineLoad load, string from)
            {
                var j = joists[i];
                double u0 = Math.Max(0, Math.Min(j.Length, AlongJ(j, p0))), u1 = Math.Max(0, Math.Min(j.Length, AlongJ(j, p1)));
                if (u1 < u0) { double t = u0; u0 = u1; u1 = t; }
                if (u1 - u0 <= 1e-9) return;
                Point2 At(double u) => j.AlongX ? new Point2(j.Start.X + u, j.Line) : new Point2(j.Line, j.Start.Y + u);
                loads[i].Lines.Add(new JoistLine { Start = At(u0), End = At(u1), A = u0, B = u1, Load = load, From = from });
            }

            // a point: on the joist under it, else shared by the two either side (the lever rule)
            foreach (var p in pts)
            {
                var near = joists.Select((j, i) => (j, i)).Where(t => AlongJ(t.j, p.where) >= -Bearing && AlongJ(t.j, p.where) <= t.j.Length + Bearing)
                                 .Select(t => (t.i, off: (t.j.AlongX ? p.where.Y : p.where.X) - t.j.Line)).ToList();
                var ways = joists.Where(j => AlongJ(j, p.where) >= -Bearing && AlongJ(j, p.where) <= j.Length + Bearing).Select(j => j.AlongX).Distinct().ToList();
                near.AddRange(under.Select((w, k) => (w, k)).Where(t => ways.Contains(t.w.alongX))
                                   .Where(t => { double u = t.w.alongX ? p.where.X : p.where.Y; return u >= t.w.lo - Bearing && u <= t.w.hi + Bearing; })
                                   .Select(t => (-(t.k + 1), (t.w.alongX ? p.where.Y : p.where.X) - t.w.line)));
                var on = near.Where(t => Math.Abs(t.off) <= Bearing).OrderBy(t => Math.Abs(t.off)).ToList();
                if (on.Count > 0) { On(on[0].i, p.where, p.load, p.from); Allocate(on[0].i, p.where, p.load, p.from); p.carried(); continue; }
                var below = near.Where(t => t.off < 0).OrderByDescending(t => t.off).ToList();
                var above = near.Where(t => t.off > 0).OrderBy(t => t.off).ToList();
                if (below.Count > 0 && above.Count > 0 && above[0].off - below[0].off <= 1.5 * sp + 1e-6)
                {
                    double g = above[0].off - below[0].off;
                    On(below[0].i, p.where, p.load.Times(above[0].off / g), p.from);
                    On(above[0].i, p.where, p.load.Times(-below[0].off / g), p.from);
                    Allocate(below[0].i, p.where, p.load.Times(above[0].off / g), p.from);
                    Allocate(above[0].i, p.where, p.load.Times(-below[0].off / g), p.from);
                    p.carried();
                }
                else result.Notes.Add(p.lost);
            }

            // a wall across the joists: a point on each one it crosses
            foreach (var (a, bare) in walls)
            {
                bool wx = a.Direction == WallDirection.WestEast;
                double c = wx ? a.Start.Y : a.Start.X, la = Dist(a.Start, a.End);
                double s0 = wx ? a.Start.X : a.Start.Y, dir = (wx ? a.End.X - a.Start.X : a.End.Y - a.Start.Y) >= 0 ? 1 : -1;
                var cross = joists.Select((j, i) => (j, i)).Where(t => t.j.AlongX != wx)
                                  .Where(t => { double u = AlongJ(t.j, wx ? new Point2(t.j.Line, c) : new Point2(c, t.j.Line)); return u >= -Bearing && u <= t.j.Length + Bearing; })
                                  .Select(t => (t.i, at: (t.j.Line - s0) * dir))
                                  .Concat(under.Select((w, k) => (w, k)).Where(t => t.w.alongX != wx && c >= t.w.lo - Bearing && c <= t.w.hi + Bearing).Select(t => (i: -(t.k + 1), at: (t.w.line - s0) * dir)))
                                  .Where(t => t.at >= -1e-6 && t.at <= la + 1e-6)
                                  .GroupBy(t => Math.Round(t.at, 6)).Select(g => g.First()).OrderBy(t => t.at).ToList();
                var runs = new List<List<(int i, double at)>>();
                foreach (var t in cross)
                    if (runs.Count > 0 && t.at - runs[runs.Count - 1].Last().at <= 1.5 * sp + 1e-6) runs[runs.Count - 1].Add(t);
                    else runs.Add(new List<(int, double)> { t });
                runs.RemoveAll(r => r.Count < 2);
                Point2 PointAt(double t) => la < 1e-9 ? a.Start : new Point2(a.Start.X + (a.End.X - a.Start.X) * t / la, a.Start.Y + (a.End.Y - a.Start.Y) * t / la);
                var carried = new LoadProfile();
                foreach (var run in runs)
                {
                    carried = carried.Plus(bare.Moved(x => x, run[0].at, run[run.Count - 1].at));
                    if (run.Any(t => t.i >= 0 && joists[t.i].ByOthers))
                    {
                        double r0 = run[0].at, r1 = run[run.Count - 1].at;
                        var part = bare.Moved(x => x - r0, r0, r1);
                        if (!part.IsEmpty)
                            result.Allocated.Add(new AllocatedLoad { LevelId = lv.Id, AreaId = joists[run.First(t => t.i >= 0 && joists[t.i].ByOthers).i].AreaId, From = a.Id, Start = PointAt(r0), End = PointAt(r1), IsLine = true, Line = part, Total = part.Total() });
                    }
                    for (int k = 0; k + 1 < run.Count; k++)
                    {
                        double t0 = run[k].at, t1 = run[k + 1].at, g = t1 - t0;
                        var left = new PointLoad(); var right = new PointLoad();
                        foreach (var st in bare.Steps)
                        {
                            double x0 = Math.Max(st.A, t0), x1 = Math.Min(st.B, t1);
                            if (x1 - x0 <= 1e-9) continue;
                            var w = st.Load.Over(x1 - x0);
                            double xm = (x0 + x1) / 2;
                            left = left + w.Times((t1 - xm) / g);
                            right = right + w.Times((xm - t0) / g);
                        }
                        if (!left.IsEmpty) On(run[k].i, PointAt(t0), left, a.Id);
                        if (!right.IsEmpty) On(run[k + 1].i, PointAt(t1), right, a.Id);
                    }
                }
                var rest = new LoadProfile();
                double from = 0;
                foreach (var run in runs) { if (run[0].at - from > 1e-9) rest = rest.Plus(bare.Moved(x => x, from, run[0].at)); from = run[run.Count - 1].at; }
                if (la - from > 1e-9) rest = rest.Plus(bare.Moved(x => x, from, la));
                // along a floor system by others (owner 2026-11-30: "allocate it as a line load for trusses to consider"): on the truss
                // under it, else shared by the two either side of it (the lever rule), stretch by stretch; its ends' reactions go on down
                if (!rest.IsEmpty)
                {
                    var same = joists.Select((j, i) => (j, i)).Where(t => t.j.ByOthers && t.j.AlongX == wx).Select(t =>
                    {
                        double u0 = ((wx ? t.j.Start.X : t.j.Start.Y) - s0) * dir, u1 = ((wx ? t.j.End.X : t.j.End.Y) - s0) * dir;
                        return (t.i, off: t.j.Line - c, lo: Math.Max(0, Math.Min(u0, u1)), hi: Math.Min(la, Math.Max(u0, u1)));
                    }).Where(t => t.hi - t.lo > 1e-6 && Math.Abs(t.off) <= 1.5 * sp + 1e-6).ToList();
                    var cuts = same.SelectMany(t => new[] { t.lo, t.hi }).Concat(rest.Steps.SelectMany(st => new[] { st.A, st.B })).OrderBy(x => x)
                                   .Aggregate(new List<double>(), (l, x) => { if (l.Count == 0 || x - l[l.Count - 1] > 1e-6) l.Add(x); return l; });
                    var alongIt = new LoadProfile(); var left = new LoadProfile();
                    string area = null;
                    for (int k = 0; k + 1 < cuts.Count; k++)
                    {
                        double t0 = cuts[k], t1 = cuts[k + 1], tm = (t0 + t1) / 2;
                        if (!rest.Steps.Any(st => tm > st.A && tm < st.B)) continue;
                        var w = rest.At(tm);
                        var here = same.Where(t => t.lo <= tm && tm <= t.hi).ToList();
                        var onIt = here.Where(t => Math.Abs(t.off) <= Bearing).OrderBy(t => Math.Abs(t.off)).ToList();
                        var lower = here.Where(t => t.off < -Bearing).OrderByDescending(t => t.off).ToList();
                        var upper = here.Where(t => t.off > Bearing).OrderBy(t => t.off).ToList();
                        if (onIt.Count > 0) { LineOn(onIt[0].i, PointAt(t0), PointAt(t1), w, a.Id); area = area ?? joists[onIt[0].i].AreaId; }
                        else if (lower.Count > 0 && upper.Count > 0 && upper[0].off - lower[0].off <= 1.5 * sp + 1e-6)
                        {
                            double g = upper[0].off - lower[0].off;
                            LineOn(lower[0].i, PointAt(t0), PointAt(t1), Part(w, upper[0].off / g), a.Id);
                            LineOn(upper[0].i, PointAt(t0), PointAt(t1), Part(w, -lower[0].off / g), a.Id);
                            area = area ?? joists[lower[0].i].AreaId;
                        }
                        else { left = left.Plus(LoadProfile.Uniform(t0, t1, w)); continue; }
                        alongIt = alongIt.Plus(LoadProfile.Uniform(t0, t1, w));
                    }
                    if (!alongIt.IsEmpty)
                    {
                        double a0 = alongIt.Start, a1 = alongIt.End;
                        var line = alongIt.Moved(x => x - a0, a0, a1);
                        result.Allocated.Add(new AllocatedLoad { LevelId = lv.Id, AreaId = area, From = a.Id, Start = PointAt(a0), End = PointAt(a1), IsLine = true, Along = true, Line = line, Total = line.Total() });
                        carried = carried.Plus(alongIt);
                        rest = left;
                    }
                }
                if (!carried.IsEmpty) result.OnJoists[a.Id] = (lv.Id, carried, rest);
                if (!rest.IsEmpty)
                    result.Notes.Add($"{a.Id} stands on the {lv.Name} framing past the joists it crosses ({rest.Total().Dead:#,0} lb D): that part is not traced down. Draw the wall or beam under it.");
            }

            // each joist with a load: its own statics, its reactions onto what holds it
            for (int i = 0; i < loads.Count; i++)
            {
                var J = loads[i];
                if (J.Points.Count == 0 && J.Lines.Count == 0) continue;
                foreach (var x in joists[i].Supports) J.Supports.Add(new BeamSupport { Name = x.Name, At = x.At, Where = x.Where, On = x.On });
                var sets = Enumerable.Range(0, 5).Select(_ => new BeamLoads()).ToArray();
                foreach (var p in J.Points)
                {
                    var v = new[] { p.Load.Dead, p.Load.Live, p.Load.RoofLive, p.Load.Snow, p.Load.Wind };
                    for (int k = 0; k < 5; k++) if (v[k] != 0) sets[k].Points.Add((p.At, v[k]));
                }
                foreach (var p in J.Lines)
                {
                    var v = new[] { p.Load.Dead, p.Load.Live, p.Load.RoofLive, p.Load.Snow, p.Load.Wind };
                    for (int k = 0; k < 5; k++) if (v[k] != 0) sets[k].Spread.Add((p.A, p.B, v[k]));
                }
                var R = BeamStatics.Reactions(J.Length, J.Supports.Select(x => x.At).ToList(), sets);
                J.Stands = R != null;
                result.Joists.Add(J);
                if (R == null) { result.Notes.Add($"A {lv.Name} joist carrying {string.Join(", ", J.Points.Select(p => p.From).Concat(J.Lines.Select(p => p.From)).Distinct())} cannot stand: not traced down."); continue; }
                string what = $"The {lv.Name} joists ({string.Join(", ", J.Points.Select(p => p.From).Concat(J.Lines.Select(p => p.From)).Distinct())})";
                for (int k = 0; k < J.Supports.Count; k++)
                {
                    var x = J.Supports[k];
                    x.Reaction = new PointLoad { Dead = R[0][k], Live = R[1][k], RoofLive = R[2][k], Snow = R[3][k], Wind = R[4][k] };
                    var up = Lifts(x.Reaction);
                    if (up != null) result.Notes.Add($"{what} pull up on {x.On} at ({x.Where.X:0.##}, {x.Where.Y:0.##}) ({up}): hold them down there.");
                    if (!IsNil(x.Reaction)) landings.Add(new Landing { Target = x.On, Where = x.Where, Load = x.Reaction, From = what, Source = member });
                }
            }
        }

        /// <summary>"BM1 via W7": a load brought down through a wall (the first wall it came through is kept).</summary>
        private static string Via(string from, string wall) => from.Contains(" via ") ? from : $"{from} via {wall}";
        /// <summary>
        /// What holds a beam up, in order along it: the building model's rule (<see cref="BeamSupports.Of(Beam, IList{Wall}, IList{Column}, IList{Beam})"/>,
        /// one for every app): every bearing wall and column under it anywhere along it, and at an end with neither, a beam.
        /// </summary>
        private static List<BeamSupport> SupportsOf(Beam m, List<Wall> bearing, List<Column> columns, List<Beam> beams) =>
            BeamSupports.Of(m, bearing, columns, beams).Select(x => new BeamSupport { Name = x.Name, At = x.At, Where = x.Where, On = x.On }).ToList();

        private static bool IsNil(PointLoad p) =>
            Math.Abs(p.Dead) < 1e-9 && Math.Abs(p.Live) < 1e-9 && Math.Abs(p.RoofLive) < 1e-9 && Math.Abs(p.Snow) < 1e-9 && Math.Abs(p.Wind) < 1e-9;

        /// <summary>The gravity loads pulling a support up (− reactions), said; null when none does.</summary>
        private static string Lifts(PointLoad p)
        {
            var up = new List<string>();
            if (p.Dead < -0.5) up.Add($"D {-p.Dead:0}");
            if (p.Live < -0.5) up.Add($"L {-p.Live:0}");
            if (p.RoofLive < -0.5) up.Add($"Lr {-p.RoofLive:0}");
            if (p.Snow < -0.5) up.Add($"S {-p.Snow:0}");
            return up.Count == 0 ? null : string.Join(", ", up) + " lb up";
        }

        /// <summary>
        /// A beam's reactions at its supports, by its own free body (<see cref="BeamStatics"/>): each load on it at its place (its
        /// floor or roof share step by step along it, each wall standing on it step by step, each point load), each kind alike
        /// (owner: never the largest over the span). Two supports: statics, an overhang past either; more: a continuous beam,
        /// EI the same along it (owner 2026-11-10). Fewer than two: it cannot stand (<see cref="BeamLoad.Stands"/>).
        /// </summary>
        private static void Reactions(BeamLoad r)
        {
            foreach (var x in r.Supports) x.Reaction = new PointLoad();
            double L = r.Span;
            if (L <= Tol) { r.Stands = r.Supports.Count > 0; return; }
            var sets = Enumerable.Range(0, 5).Select(_ => new BeamLoads()).ToArray();
            double[] Kinds(GravityLoad g) => new[] { g.Dead, g.Live, g.RoofLive, g.Snow, g.Wind };
            void Spread(double a, double e, LineLoad q)
            {
                a = Math.Max(0, Math.Min(L, a)); e = Math.Max(0, Math.Min(L, e));
                if (e - a <= Tol || q == null) return;
                var v = Kinds(q);
                for (int k = 0; k < 5; k++) if (v[k] != 0) sets[k].Spread.Add((a, e, v[k]));
            }
            if (r.FromLevelProfile == null || r.FromLevelProfile.IsEmpty) Spread(0, L, r.FromLevel);
            else foreach (var st in r.FromLevelProfile.Steps) Spread(st.A, st.B, st.Load);
            foreach (var p in r.Partials) Spread(p.A, p.B, p.Load);
            foreach (var p in r.Points)
            {
                var v = Kinds(p.Load);
                for (int k = 0; k < 5; k++) if (v[k] != 0) sets[k].Points.Add((Math.Max(0, Math.Min(L, p.At)), v[k]));
            }
            if (r.OwnPlf > 0) sets[0].Spread.Add((0, L, r.OwnPlf));
            var R = BeamStatics.Reactions(L, r.Supports.Select(x => x.At).ToList(), sets);
            r.Stands = R != null;
            if (R == null) return;
            for (int i = 0; i < r.Supports.Count; i++)
                r.Supports[i].Reaction = new PointLoad { Dead = R[0][i], Live = R[1][i], RoofLive = R[2][i], Snow = R[3][i], Wind = R[4][i] };
        }

        /// <summary>
        /// A level's beams solved together: each one's reactions with what lands on it (<paramref name="fixedPoints"/>: the
        /// columns and the walls' posts) and the reactions of the beams bearing on it. Where beams bear on each other round a
        /// loop (reciprocal framing, as at a corner of overhangs or an opening framed pinwheel-fashion) each reaction depends on
        /// the others: R = R0 + A R, linear. It is solved by going round until nothing changes, each pass carried before
        /// carrier (a level with no loop is done in one pass and confirmed by a second). A beam landing partway along another
        /// passes on only a share of its load (a / L &lt; 1), so a loop converges to the exact answer. A loop of beams resting only
        /// on each other's ends, with nothing under them, passes all of it on and never does: a mechanism. It is said so, and
        /// those ends are left untraced.
        /// </summary>
        private static void SolveBeams(List<Beam> order, List<Line> lines, Dictionary<string, BeamLoad> all,
                                       Dictionary<string, List<ConcentratedLoad>> fixedPoints, Level lv, List<string> notes)
        {
            if (order.Count == 0) return;
            var ids = new HashSet<string>(order.Select(m => m.Id));
            var lineOf = order.ToDictionary(m => m.Id, m => lines.First(l => l.IsBeam && l.Id == m.Id));
            double Size(PointLoad p) => Math.Abs(p.Dead) + Math.Abs(p.Live) + Math.Abs(p.RoofLive) + Math.Abs(p.Snow) + Math.Abs(p.Wind);
            var got = new Dictionary<string, PointLoad[]>();
            const int MostPasses = 5000;
            var moving = new HashSet<string>();
            int pass;
            for (pass = 0; pass < MostPasses; pass++)
            {
                moving.Clear();
                double change = 0, scale = 0;
                foreach (var m in order)
                {
                    var r = all[m.Id];
                    var me = lineOf[m.Id];
                    r.Points.Clear();
                    r.Points.AddRange(fixedPoints[m.Id]);
                    foreach (var o in order)
                    {
                        if (o.Id == m.Id || !got.TryGetValue(o.Id, out var ro)) continue;
                        var os = all[o.Id].Supports;
                        for (int i = 0; i < os.Count; i++)
                            if (os[i].On == m.Id)
                                r.Points.Add(new ConcentratedLoad { Where = os[i].Where, At = Along(me, os[i].Where), Load = ro[i], From = o.Id, Source = o.Id });
                    }
                    Reactions(r);
                    var now = r.Supports.Select(x => x.Reaction).ToArray();
                    double size = now.Sum(Size);
                    double d = got.TryGetValue(m.Id, out var was) && was.Length == now.Length
                        ? now.Select((x, i) => Size(x + was[i].Times(-1))).Sum()
                        : size;
                    if (d > 1e-9 * (1 + size)) moving.Add(m.Id);
                    change += d;
                    scale += size;
                    got[m.Id] = now;
                }
                if (pass > 0 && change <= 1e-9 * (1 + scale)) break;
            }

            // the loops: beams that, following what holds them up, come back to themselves
            bool Reaches(string from, string to)
            {
                var seen = new HashSet<string>();
                var next = new Stack<string>(new[] { from });
                while (next.Count > 0)
                {
                    var x = next.Pop();
                    foreach (var on in all[x].Supports.Select(s => s.On))
                    {
                        if (on == null || !ids.Contains(on)) continue;
                        if (on == to) return true;
                        if (seen.Add(on)) next.Push(on);
                    }
                }
                return false;
            }
            var loop = order.Where(m => Reaches(m.Id, m.Id)).Select(m => m.Id).ToList();
            if (pass < MostPasses)
            {
                if (loop.Count > 0)
                    notes.Add($"{string.Join(", ", loop)} at {lv.Name} bear on each other round a loop (reciprocal framing): solved together, each reaction with what comes back round the loop.");
                return;
            }

            // a mechanism: the ends in the loop that rest on another's end, with nothing under them, carry nothing
            var said = new List<Point2>();
            int cut = 0;
            foreach (var m in order.Where(m => moving.Contains(m.Id)))
            {
                var r = all[m.Id];
                foreach (var x in r.Supports.Where(x => x.Name == "start" || x.Name == "end"))
                {
                    var on = x.On;
                    if (on == null || !moving.Contains(on) || !order.Any(o => o.Id == on && (Dist(o.Start, x.Where) <= Bearing || Dist(o.End, x.Where) <= Bearing))) continue;
                    cut++;
                    x.On = null;
                    if (said.Any(q => Dist(q, x.Where) <= Bearing)) continue;
                    said.Add(x.Where);
                    notes.Add($"{m.Id} and {on} at {lv.Name} rest on each other's ends at ({x.Where.X:0.##}, {x.Where.Y:0.##}) with nothing under them: a mechanism, not traced down there. Draw a column, a post or a wall under that point.");
                }
            }
            if (cut > 0) SolveBeams(order, lines, all, fixedPoints, lv, notes);
            else notes.Add($"The beams {string.Join(", ", moving)} at {lv.Name} bearing on each other do not settle: their reactions are not reliable.");
        }

        /// <summary>A floor or roof on a level: where it is and which way its framing spans.</summary>
        private sealed class Plate
        {
            public Region Region;
            public SpanDirection Span;
            public double Overhang;
            /// <summary>Its joists' or rafters' spacing (ft): a beam running along them carries half of it each side.</summary>
            public double Spacing;
            /// <summary>
            /// The framing areas it is made of, each with its rectangle here (eaves and all): those running the same way on one
            /// diaphragm, its joists running through from one to the next (owner 2026-11-11); each loaded by its use, else the
            /// level's. Null: a sloped roof, framed across its ridge.
            /// </summary>
            public List<(FramingArea a, Rect2 r)> Areas;
            /// <summary>The wind on it (the roof, in the uplift pass), else null.</summary>
            public RoofWindCase Wind;
            /// <summary>The diaphragm it is on (null: a sloped roof).</summary>
            public string Diaphragm;
            public bool IsRoof;
            /// <summary>Its own loads over all of it, no zones (a gable's ceiling); null: the level's, its areas' uses and zones.</summary>
            public AreaLoad Own;
            /// <summary>Its name in the accounts (null: "rafters" or "joists" and the way).</summary>
            public string Name;
            /// <summary>
            /// Floor trusses (HEIGHTS-RULES H7): the walls and beams its trusses bear on at their ends; a line across it that is
            /// none of them (a wall a truss passes over) takes none of it. Null: joists, every line under it.
            /// </summary>
            public HashSet<string> Bearings;
        }

        /// <param name="ceiling">A gable's or hip's ceiling loads (psf on plan, its joists' weight in), when entered: the roof level's diaphragm framing, plates of their own.</param>
        /// <summary>The walls, beams and columns the trusses of these areas bear on at their ends (<see cref="Joists.EndBearings"/>).</summary>
        private static HashSet<string> TrussBearings(Building b, Level lv, bool ceiling, IEnumerable<string> areaIds)
        {
            var ids = new HashSet<string>(areaIds);
            var members = ceiling ? Joists.CeilingOf(b, lv) : Joists.Of(b, lv);
            return new HashSet<string>(members.Where(j => j.Kind == JoistKind.Trusses && ids.Contains(j.AreaId)).SelectMany(j => j.Supports.Select(x => x.On)).Where(x => x != null));
        }

        private static List<Plate> Plates(Building b, Level lv, Level roofLevel, RoofWindCase wind, AreaLoad ceiling = null)
        {
            var list = new List<Plate>();
            bool isRoof = roofLevel != null && lv.Id == roofLevel.Id;
            double o = isRoof ? Math.Max(0, b.Roof?.Overhang ?? 0) : 0;
            Rect2 Grow(Rect2 r) => new Rect2(r.X0 - o, r.Y0 - o, r.X1 + o, r.Y1 + o);
            if (isRoof && b.Roof != null && b.Roof.IsSloped)
            {
                var plan = b.RoofPlan();
                if (plan.IsEmpty) return list;
                // a sectioned roof (hips, valleys, wings, dormers): its rafters carry it by its own statics (SectionedRoof), no plate
                bool sectioned = RoofFrame.IsSectioned(b);
                // rafters or trusses run across the ridge
                var span = b.EffectiveRidge() == RidgeAxis.WestEast ? SpanDirection.SouthNorth : SpanDirection.WestEast;
                if (!sectioned) list.Add(new Plate { Region = Region.Of(new[] { Grow(plan) }), Span = span, Overhang = o, Wind = wind, IsRoof = true, Spacing = (b.Defaults?.RafterSpacing ?? 0) / 12 });
                // the ceiling (owner 2026-11-12): the roof level's diaphragm at the wall tops, separate from the roof above, its
                // framing areas the ceiling joists, laid out as a floor's (no eaves), loaded by the ceiling entry; none when turned
                // off (a vault) or not entered
                if (ceiling == null || !b.Roof.HasCeilingJoists) return list;
                o = 0;
            }
            bool isCeiling = isRoof && b.Roof != null && b.Roof.IsSloped;
            // one plate per way the framing runs on a diaphragm (owner 2026-11-10/11): its joists run that way through every area
            // framed so and end where the framing turns, so what lands on it goes to the walls and beams under it; a flat roof's
            // eaves grow the areas' sides on the diaphragm's outline only
            var holes = b.OpeningsCutting(lv).SelectMany(x => x.Pieces).ToList();
            foreach (var d in b.Diaphragms.Where(d => d.LevelId == lv.Id && d.Pieces != null && d.Pieces.Count > 0))
            {
                var whole = Region.Of(d.Pieces);
                bool Out(double x, double y) => !whole.Contains(x, y, 0);
                // the areas running the same way are one plate: its joists run through from one to the next (owner 2026-11-11)
                foreach (var run in (d.Framing ?? new List<FramingArea>()).GroupBy(a => (a.Span, kind: Joists.KindOf(d, a))))
                {
                    var rects = new List<(FramingArea a, Rect2 r)>();
                    foreach (var a in run)
                    {
                        var r = a.Rect;
                        double mx = (r.X0 + r.X1) / 2, my = (r.Y0 + r.Y1) / 2, e = 1e-3;
                        var grown = o <= 0 ? r : new Rect2(Out(r.X0 - e, my) ? r.X0 - o : r.X0, Out(mx, r.Y0 - e) ? r.Y0 - o : r.Y0,
                                                           Out(r.X1 + e, my) ? r.X1 + o : r.X1, Out(mx, r.Y1 + e) ? r.Y1 + o : r.Y1);
                        rects.Add((a, grown));
                    }
                    list.Add(new Plate { Region = Region.Of(rects.Select(x => x.r)).Minus(holes), Span = run.Key.Span, Overhang = o, Wind = isRoof && !isCeiling ? wind : null, Areas = rects, Diaphragm = d.Id,
                                         IsRoof = isRoof && !isCeiling, Spacing = run.Key.kind == JoistKind.Trusses ? Joists.TrussSpacingOf(b) : (isRoof ? b.Defaults?.RafterSpacing ?? 0 : b.Defaults?.FloorJoistSpacing ?? 0) / 12,
                                         Own = isCeiling ? ceiling : null, Name = run.Key.kind == JoistKind.Trusses ? "trusses " + (run.Key.Span == SpanDirection.WestEast ? "W-E" : "S-N") : isCeiling ? "ceiling joists " + (run.Key.Span == SpanDirection.WestEast ? "W-E" : "S-N") : null,
                                         Bearings = run.Key.kind == JoistKind.Trusses ? TrussBearings(b, lv, isCeiling, run.Select(a => a.Id)) : null });
                }
            }
            return list;
        }

        /// <summary>
        /// The tributary width on a bearing line from every plate on the level, the most to an edge past any eave, the most line
        /// load (each kind, along the line: the area loads across the tributary strip, a zone's in its part) and the zones met.
        /// </summary>
        /// <remarks>
        /// Every line's share at once, the lines across the framing first: a beam running along it (<see cref="AlongStrips"/>)
        /// gets the strip beside it from them, taken as they are found (so none is counted twice), but never from a member it
        /// carries (<paramref name="carries"/>): a girder takes nothing off the beams framing into it (owner 2026-11-10).
        /// </remarks>
        private static Dictionary<Line, (double lo, double hi, double edge, LineLoad load, List<string> zones, double span, LoadProfile profile)> Tributaries(
            List<Line> lines, List<Plate> plates, AreaLoad area, Func<FramingArea, AreaLoad> useOf, List<LoadZone> zones, Func<LineLoad, LineLoad, LineLoad> pick, Func<Line, Line, bool> carries,
            out List<AreaCheck> accounts, out List<PlateLoad> plateLoads)
        {
            var per = lines.ToDictionary(l => l, l => new List<(Plate p, double lo, double hi, double edge, LineLoad load, List<string> zones, double span, LoadProfile profile, LoadProfile widths)>());
            var taken = new Dictionary<(Line, Plate), List<(double fa, double ga, double ov, PointLoad total)>>();
            var takenZones = new Dictionary<(Line, Plate), List<string>>();
            var applied = new Dictionary<Plate, (double area, PointLoad load, PointLoad mx, PointLoad my)>();
            // each framing area of a plate loaded by its use (a part of the span, as a zone is), the rest by the level's
            foreach (var p in plates)
            {
                // trusses: only the lines they bear on at their ends (a wall they pass over takes none, HEIGHTS-RULES H7)
                var mine = p.Bearings == null ? lines : lines.Where(w => !Across(w, p) || p.Bearings.Contains(w.Id)).ToList();
                var strips = AlongStrips(p, mine);
                var parts = (p.Areas ?? new List<(FramingArea a, Rect2 r)>()).Select(x => (x.r, q: useOf(x.a))).Where(x => x.q != null).ToList();
                foreach (var x in strips) { taken[(x.m, p)] = new List<(double, double, double, PointLoad)>(); takenZones[(x.m, p)] = new List<string>(); }
                foreach (var w in mine.Where(w => Across(w, p)))
                {
                    var (lo, hi, edge, load, z, span) = Tributary(w, p, mine, strips, carries, taken, takenZones, p.Own ?? area, parts, p.Own != null ? new List<LoadZone>() : zones, pick, out var one, out var wide);
                    per[w].Add((p, lo, hi, edge, load, z, span, one, wide));
                }
                applied[p] = Leftovers(p, mine, strips, taken, takenZones, p.Own ?? area, parts, p.Own != null ? new List<LoadZone>() : zones);
            }
            foreach (var p in plates)
                foreach (var x in AlongStrips(p, p.Bearings == null ? lines : lines.Where(w => !Across(w, p) || p.Bearings.Contains(w.Id)).ToList()))
                {
                    var (lo, hi, load) = AlongStrip(x.m, p, x.a, x.b, taken[(x.m, p)], pick, out var one, out var wide);
                    per[x.m].Add((p, lo, hi, 0, load, takenZones[(x.m, p)], 0, one, wide));
                }
            // the account, plate by plate: what its lines carry from it against its area loads over its area
            accounts = new List<AreaCheck>();
            plateLoads = new List<PlateLoad>();
            foreach (var p in plates)
            {
                var carried = per.Values.SelectMany(v => v).Where(t => t.p == p).Aggregate(new PointLoad(), (sum, t) => sum + t.profile.Total());
                var (sq, load, mx, my) = applied[p];
                plateLoads.Add(new PlateLoad
                {
                    Diaphragm = p.Diaphragm, Area = sq, Total = load, MomentX = mx, MomentY = my,
                    Framing = p.Name ?? (p.IsRoof ? "rafters " : "joists ") + (p.Span == SpanDirection.WestEast ? "W-E" : "S-N"),
                });
                double Share(double a, double c) => Math.Abs(a) < 1e-6 ? (Math.Abs(c) < 1e-3 ? 0 : -1) : (a - c) / a;
                var shares = new[] { Share(load.Dead, carried.Dead), Share(load.Live, carried.Live), Share(load.RoofLive, carried.RoofLive), Share(load.Snow, carried.Snow) };
                accounts.Add(new AreaCheck
                {
                    Diaphragm = p.Diaphragm, Area = sq, Applied = load, Carried = carried, Off = shares.OrderByDescending(Math.Abs).First(),
                    Framing = p.Name ?? (p.IsRoof ? "rafters " : "joists ") + (p.Span == SpanDirection.WestEast ? "W-E" : "S-N"),
                });
            }
            var result = new Dictionary<Line, (double, double, double, LineLoad, List<string>, double, LoadProfile)>();
            foreach (var kv in per)
            {
                // the plates on a line add where they meet it at the same place (a wall between two framing areas carries
                // both sides); along it, the most is taken
                var parts = kv.Value.Where(t => t.hi > 0).ToList();
                double edgeMax = 0, spanMax = 0;
                var met = new List<string>();
                foreach (var t in parts)
                {
                    edgeMax = Math.Max(edgeMax, t.edge - t.p.Overhang); spanMax = Math.Max(spanMax, t.span);
                    met.AddRange(t.zones.Where(x => !met.Contains(x)));
                }
                if (parts.Count == 0) { result[kv.Key] = (0, 0, 0, new LineLoad(), met, 0, new LoadProfile()); continue; }
                LoadProfile profile, widths;
                LineLoad most = null;
                double tMin, tMax;
                if (parts.All(t => !t.profile.IsEmpty && !t.widths.IsEmpty))
                {
                    profile = parts.Skip(1).Aggregate(parts[0].profile, (sum, t) => sum.Plus(t.profile));
                    widths = parts.Skip(1).Aggregate(parts[0].widths, (sum, t) => sum.Plus(t.widths));
                    foreach (var st in profile.Steps) most = pick(most, st.Load);
                    tMin = widths.Steps.Min(x => x.Load.Dead);
                    tMax = widths.Steps.Max(x => x.Load.Dead);
                }
                else
                {
                    // no profile to add by place (a line of no length): the largest
                    profile = new LoadProfile();
                    foreach (var t in parts) { most = pick(most, t.load); profile = profile.Combine(t.profile, pick); }
                    tMin = parts.Min(t => t.lo); tMax = parts.Max(t => t.hi);
                }
                result[kv.Key] = (tMin, tMax, edgeMax, most ?? new LineLoad(), met, spanMax, profile);
            }
            return result;
        }

        /// <summary>Whether a line is across a plate's framing: the joists or rafters bear on it.</summary>
        private static bool Across(Line w, Plate p) =>
            p.Span == SpanDirection.WestEast ? w.Dir == WallDirection.SouthNorth : w.Dir == WallDirection.WestEast;

        /// <summary>
        /// The line load from a strip across the span (from <paramref name="f"/> to <paramref name="g"/>) at <paramref name="s"/>
        /// along the line: the level's area loads, a framing area's use where it has one (<paramref name="parts"/>), a zone's
        /// where it covers (the larger of each kind where zones overlap; a zone wins over a use).
        /// </summary>
        private static LineLoad Strip(bool alongX, double s, double f, double g, AreaLoad area, List<(Rect2 r, AreaLoad q)> parts, List<LoadZone> zones, List<string> met)
        {
            var here = zones.Where(z => alongX ? z.Y0 + Tol < s && s < z.Y1 - Tol : z.X0 + Tol < s && s < z.X1 - Tol)          // inside it, not only touching its edge
                            .Select(z => (z, a: alongX ? z.X0 : z.Y0, b: alongX ? z.X1 : z.Y1))
                            .Where(x => x.b > f + Tol && x.a < g - Tol).ToList();
            // the framing areas with a use across this strip (a hallway in a run of joists): their loads in their part of it
            var uses = (parts ?? new List<(Rect2 r, AreaLoad q)>()).Where(x => alongX ? x.r.Y0 - Tol <= s && s <= x.r.Y1 + Tol : x.r.X0 - Tol <= s && s <= x.r.X1 + Tol)
                            .Select(x => (x.q, a: alongX ? x.r.X0 : x.r.Y0, b: alongX ? x.r.X1 : x.r.Y1))
                            .Where(x => x.b > f + Tol && x.a < g - Tol).ToList();
            if (here.Count == 0 && uses.Count == 0) return area.Times(g - f);
            var cuts = new List<double> { f, g };
            foreach (var x in here) { if (x.a > f && x.a < g) cuts.Add(x.a); if (x.b > f && x.b < g) cuts.Add(x.b); }
            foreach (var x in uses) { if (x.a > f && x.a < g) cuts.Add(x.a); if (x.b > f && x.b < g) cuts.Add(x.b); }
            cuts = cuts.Distinct().OrderBy(c => c).ToList();
            var sum = new LineLoad();
            for (int k = 0; k + 1 < cuts.Count; k++)
            {
                double m = (cuts[k] + cuts[k + 1]) / 2, len = cuts[k + 1] - cuts[k];
                var cover = here.Where(x => x.a <= m && m <= x.b).ToList();
                AreaLoad q = uses.Where(x => x.a <= m && m <= x.b).Select(x => x.q).FirstOrDefault() ?? area;
                if (cover.Count > 0)
                {
                    q = new AreaLoad { Dead = cover.Max(x => x.z.Load.Dead), Live = cover.Max(x => x.z.Load.Live), RoofLive = cover.Max(x => x.z.Load.RoofLive), Snow = cover.Max(x => x.z.Load.Snow) };
                    foreach (var x in cover) if (!met.Contains(x.z.Name)) met.Add(x.z.Name);
                }
                sum += q.Times(len);
            }
            return sum;
        }

        /// <summary>
        /// The tributary width of a plate's framing on a bearing line (ft): the least and the most along it, and the most taken to
        /// an edge with no support (0, 0 when the framing runs along the line or the plate does not reach it).
        /// </summary>
        private static (double lo, double hi, double edge, LineLoad load, List<string> zones, double span) Tributary(Line w, Plate p, List<Line> all,
            List<(Line m, double c, double h, double a, double b)> strips, Func<Line, Line, bool> carries,
            Dictionary<(Line, Plate), List<(double fa, double ga, double ov, PointLoad total)>> taken, Dictionary<(Line, Plate), List<string>> takenZones,
            AreaLoad area, List<(Rect2 r, AreaLoad q)> parts, List<LoadZone> zones, Func<LineLoad, LineLoad, LineLoad> pick, out LoadProfile profile, out LoadProfile widths)
        {
            profile = new LoadProfile();
            widths = new LoadProfile();
            var steps = new List<ProfileStep>();
            var wsteps = new List<ProfileStep>(); // the tributary width at each step (as Dead), added to the other plates' at the same place
            LineLoad most = null;
            var met = new List<string>();
            // joists running W-E bear on S-N lines, and the other way round
            bool alongX = p.Span == SpanDirection.WestEast;
            if (!Across(w, p)) return (0, 0, 0, new LineLoad(), met, 0);
            double c0 = alongX ? w.Start.X : w.Start.Y;                                   // the line's position across the span
            double s0 = alongX ? Math.Min(w.Start.Y, w.End.Y) : Math.Min(w.Start.X, w.End.X);
            double s1 = alongX ? Math.Max(w.Start.Y, w.End.Y) : Math.Max(w.Start.X, w.End.X);

            // the other bearing lines across the span: (position, from, to)
            var lines = all.Where(o => !(o.Id == w.Id && o.IsBeam == w.IsBeam) && o.Dir == w.Dir)
                           .Select(o => alongX ? (c: o.Start.X, a: Math.Min(o.Start.Y, o.End.Y), b: Math.Max(o.Start.Y, o.End.Y))
                                               : (c: o.Start.Y, a: Math.Min(o.Start.X, o.End.X), b: Math.Max(o.Start.X, o.End.X))).ToList();
            var cells = p.Region.Cells().ToList();
            int n = Math.Max(1, (int)Math.Ceiling((s1 - s0) / Step));
            double lo = double.MaxValue, hi = 0, edge = 0, span = 0;
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                double s = s0 + (i + 0.5) * (s1 - s0) / n;
                // the plate's extent across the span through this point of the line
                var spans = cells.Where(c => alongX ? c.Y0 <= s && s <= c.Y1 : c.X0 <= s && s <= c.X1)
                                 .Select(c => alongX ? (c.X0, c.X1) : (c.Y0, c.Y1)).OrderBy(x => x.Item1).ToList();
                var merged = new List<(double a, double b)>();
                foreach (var (x0, x1) in spans)
                    if (merged.Count > 0 && x0 <= merged[merged.Count - 1].b + Tol) merged[merged.Count - 1] = (merged[merged.Count - 1].a, Math.Max(merged[merged.Count - 1].b, x1));
                    else merged.Add((x0, x1));
                var hit = merged.Where(m => c0 >= m.a - Tol && c0 <= m.b + Tol).ToList();
                if (hit.Count == 0) { lo = 0; continue; }
                double a = hit.Min(m => m.a), bb = hit.Max(m => m.b);
                any = true;
                // a line within Bearing of this one is the same line (drawn by hand)
                var here = lines.Where(l => l.a - Tol <= s && s <= l.b + Tol && Math.Abs(l.c - c0) > Bearing).Select(l => l.c).ToList();
                var below = here.Where(c => c < c0 && c >= a - Tol).DefaultIfEmpty(double.NaN).Max();
                var above = here.Where(c => c > c0 && c <= bb + Tol).DefaultIfEmpty(double.NaN).Min();
                double left = double.IsNaN(below) ? c0 - a : (c0 - below) / 2;
                double right = double.IsNaN(above) ? bb - c0 : (above - c0) / 2;
                if (double.IsNaN(below)) edge = Math.Max(edge, c0 - a);
                if (double.IsNaN(above)) edge = Math.Max(edge, bb - c0);
                // the framing landing on it spans to the next line on each side (to the edge where there is none on either)
                span = Math.Max(span, double.IsNaN(below) && double.IsNaN(above) ? Math.Max(c0 - a, bb - c0)
                                      : Math.Max(double.IsNaN(below) ? 0 : c0 - below, double.IsNaN(above) ? 0 : above - c0));
                double t = Math.Max(0, left) + Math.Max(0, right);
                lo = Math.Min(lo, t); hi = Math.Max(hi, t);
                double f = c0 - Math.Max(0, left), g = c0 + Math.Max(0, right);
                var strip = Strip(alongX, s, f, g, area, parts, zones, met);
                if (p.Wind != null) strip.Wind += WindAcross(p.Wind, alongX, s, f, g);
                double st = alongX ? w.Start.Y : w.Start.X, half = (s1 - s0) / n / 2;
                // less the strips the beams along the framing take (each counted once, on the beam): the share of this
                // step inside a strip, over the part of the span the beam runs along; never off a member the beam carries
                foreach (var ts in strips)
                {
                    if (carries(ts.m, w)) continue;
                    double ov = Math.Min(s + half, ts.c + ts.h) - Math.Max(s - half, ts.c - ts.h);
                    double fa = Math.Max(f, ts.a), ga = Math.Min(g, ts.b);
                    if (ov <= 1e-9 || ga - fa <= 1e-9) continue;
                    var off = Strip(alongX, s, fa, ga, area, parts, zones, takenZones[(ts.m, p)]);
                    if (p.Wind != null) off.Wind += WindAcross(p.Wind, alongX, s, fa, ga);
                    strip = Less(strip, off, Math.Min(1, ov / (2 * half)));
                    taken[(ts.m, p)].Add((fa, ga, ov, off.Over(ov)));
                }
                most = pick(most, strip);
                steps.Add(new ProfileStep { A = Math.Min(Math.Abs(s - half - st), Math.Abs(s + half - st)), B = Math.Max(Math.Abs(s - half - st), Math.Abs(s + half - st)), Load = strip });
                wsteps.Add(new ProfileStep { A = steps[steps.Count - 1].A, B = steps[steps.Count - 1].B, Load = new LineLoad { Dead = t } });
            }
            profile = LoadProfile.Of(steps, pick);
            widths = LoadProfile.Of(wsteps, LineLoad.Max);
            return any ? (lo, hi, edge, most ?? new LineLoad(), met, span) : (0, 0, 0, new LineLoad(), new List<string>(), 0);
        }

        private static LineLoad Less(LineLoad a, LineLoad b, double k) => new LineLoad
        {
            Dead = a.Dead - k * b.Dead, Live = a.Live - k * b.Live, RoofLive = a.RoofLive - k * b.RoofLive, Snow = a.Snow - k * b.Snow, Wind = a.Wind - k * b.Wind,
        };

        /// <summary>
        /// The beams running along a plate's framing (trimmers, beams parallel to the joists or rafters) and the strip each
        /// carries: half a spacing each side (<see cref="Plate.Spacing"/>), less where another line along the framing is nearer.
        /// Each: the beam, its position across the span, the strip's half width, and where it runs along the span.
        /// </summary>
        private static List<(Line m, double c, double h, double a, double b)> AlongStrips(Plate p, List<Line> all)
        {
            var list = new List<(Line m, double c, double h, double a, double b)>();
            bool alongX = p.Span == SpanDirection.WestEast;
            var dir = alongX ? WallDirection.WestEast : WallDirection.SouthNorth;
            (double c, double a, double b) Of(Line o) => alongX ? (o.Start.Y, Math.Min(o.Start.X, o.End.X), Math.Max(o.Start.X, o.End.X))
                                                                : (o.Start.X, Math.Min(o.Start.Y, o.End.Y), Math.Max(o.Start.Y, o.End.Y));
            var par = all.Where(o => o.Dir == dir).ToList();
            // the walls too (owner 2026-11-11: a strip of floor beside a wall is its load; none is dropped): the rim or edge joist
            // over a wall along the framing, an interior wall's joist beside it. With no spacing, each is listed with no strip,
            // to take what no line across the framing reaches (Leftovers).
            foreach (var m in par)
            {
                var (c, a, b) = Of(m);
                double h = Math.Max(0, p.Spacing / 2);
                foreach (var o in par)
                {
                    if (ReferenceEquals(o, m)) continue;
                    var (oc, oa, ob) = Of(o);
                    if (ob <= a + Tol || oa >= b - Tol) continue;
                    double d = Math.Abs(oc - c);
                    if (d > Bearing) h = Math.Min(h, d / 2);
                    else if (par.IndexOf(o) < par.IndexOf(m)) h = 0; // the same line twice (a beam on a wall): the first takes the strip
                }
                list.Add((m, c, h, a, b));
            }
            return list;
        }

        /// <summary>
        /// What no line across the framing reaches (an eave past the end walls, its corners): row by row across the plate, each
        /// piece of it with no wall or beam across it goes onto the nearest line along the framing (the outlookers and the edge
        /// joist bear on it), over its part beside the piece, a piece past its end on its last foot (owner 2026-11-11: no area
        /// load is dropped). Returns the plate's area (sq ft) and its area loads over it: the account's other side.
        /// </summary>
        private static (double area, PointLoad load, PointLoad mx, PointLoad my) Leftovers(Plate p, List<Line> all, List<(Line m, double c, double h, double a, double b)> strips,
            Dictionary<(Line, Plate), List<(double fa, double ga, double ov, PointLoad total)>> taken, Dictionary<(Line, Plate), List<string>> takenZones,
            AreaLoad area, List<(Rect2 r, AreaLoad q)> parts, List<LoadZone> zones)
        {
            bool alongX = p.Span == SpanDirection.WestEast;
            var cells = p.Region.Cells().ToList();
            var sum = new PointLoad();
            PointLoad mx = new PointLoad(), my = new PointLoad();
            double sq = 0;
            if (cells.Count == 0) return (0, sum, mx, my);
            var across = all.Where(o => Across(o, p)).Select(o => alongX ? (c: o.Start.X, a: Math.Min(o.Start.Y, o.End.Y), b: Math.Max(o.Start.Y, o.End.Y))
                                                                         : (c: o.Start.Y, a: Math.Min(o.Start.X, o.End.X), b: Math.Max(o.Start.X, o.End.X))).ToList();
            var targets = strips.Where(t => t.b - t.a > Tol).ToList();
            // the rows: between the cells' edges and the lines' ends, so no row straddles a change
            var cuts = cells.SelectMany(c => alongX ? new[] { c.Y0, c.Y1 } : new[] { c.X0, c.X1 }).ToList();
            double u0 = cuts.Min(), u1 = cuts.Max();
            cuts.AddRange(across.SelectMany(l => new[] { l.a, l.b }).Where(x => x > u0 && x < u1));
            cuts = cuts.OrderBy(x => x).Aggregate(new List<double>(), (l, x) => { if (l.Count == 0 || x - l[l.Count - 1] > 1e-6) l.Add(x); return l; });
            double Gap((Line m, double c, double h, double a, double b) t, double s, double a, double b)
            {
                double dx = Math.Max(0, Math.Max(t.a - b, a - t.b)), dy = t.c - s;
                return Math.Sqrt(dx * dx + dy * dy);
            }
            for (int k = 0; k + 1 < cuts.Count; k++)
            {
                int n = Math.Max(1, (int)Math.Ceiling((cuts[k + 1] - cuts[k]) / Step));
                double ds = (cuts[k + 1] - cuts[k]) / n;
                for (int i = 0; i < n; i++)
                {
                    double s = cuts[k] + (i + 0.5) * ds;
                    var row = cells.Where(c => alongX ? c.Y0 < s && s < c.Y1 : c.X0 < s && s < c.X1)
                                   .Select(c => alongX ? (a: c.X0, b: c.X1) : (a: c.Y0, b: c.Y1)).OrderBy(x => x.a).ToList();
                    var merged = new List<(double a, double b)>();
                    foreach (var (x0, x1) in row)
                        if (merged.Count > 0 && x0 <= merged[merged.Count - 1].b + Tol) merged[merged.Count - 1] = (merged[merged.Count - 1].a, Math.Max(merged[merged.Count - 1].b, x1));
                        else merged.Add((x0, x1));
                    foreach (var m in merged)
                    {
                        sq += (m.b - m.a) * ds;
                        // its loads as applied, in pieces of a foot at most, each where it is (the roof's free body: the roof's
                        // wind too in the uplift pass)
                        int np = Math.Max(1, (int)Math.Ceiling((m.b - m.a) / 1.0));
                        for (int j = 0; j < np; j++)
                        {
                            double f = m.a + (m.b - m.a) * j / np, g = m.a + (m.b - m.a) * (j + 1) / np;
                            var q = Strip(alongX, s, f, g, area, parts, zones, new List<string>());
                            if (p.Wind != null) q.Wind += WindAcross(p.Wind, alongX, s, f, g);
                            var piece = q.Over(ds);
                            double px = alongX ? (f + g) / 2 : s, py = alongX ? s : (f + g) / 2;
                            sum += piece;
                            mx += piece.Times(px);
                            my += piece.Times(py);
                        }
                        if (across.Any(l => l.a - Tol <= s && s <= l.b + Tol && l.c >= m.a - Tol && l.c <= m.b + Tol)) continue;
                        if (targets.Count == 0) continue; // nothing to take it: the account says so
                        var to = targets.OrderBy(t => Gap(t, s, m.a, m.b)).First();
                        void Put(double f, double g, double fa, double ga, double ov)
                        {
                            var q = Strip(alongX, s, f, g, area, parts, zones, takenZones[(to.m, p)]);
                            if (p.Wind != null) q.Wind += WindAcross(p.Wind, alongX, s, f, g);
                            taken[(to.m, p)].Add((fa, ga, ov, q.Over(ds)));
                        }
                        double lo = Math.Max(m.a, to.a), hi = Math.Min(m.b, to.b), foot = Math.Min(1.0, to.b - to.a);
                        bool beside = hi - lo > 1e-9;
                        if (beside) Put(lo, hi, lo, hi, ds);
                        if (m.a < to.a - 1e-9) Put(m.a, Math.Min(m.b, to.a), to.a, to.a + foot, beside ? 0 : ds);
                        if (m.b > to.b + 1e-9) Put(Math.Max(m.a, to.b), m.b, to.b - foot, to.b, beside ? 0 : ds);
                    }
                }
            }
            return (sq, sum, mx, my);
        }

        /// <summary>
        /// The floor or roof a beam running along the framing carries: what it took from the lines across the framing beside
        /// it (<see cref="Tributaries"/>), half a spacing each side where there is floor (none over an opening) and where no
        /// member it carries has it, spread step by step along it as found.
        /// </summary>
        private static (double lo, double hi, LineLoad load) AlongStrip(Line w, Plate p, double a0, double b0,
            List<(double fa, double ga, double ov, PointLoad total)> got, Func<LineLoad, LineLoad, LineLoad> pick, out LoadProfile profile, out LoadProfile widths)
        {
            profile = new LoadProfile();
            widths = new LoadProfile();
            var wsteps = new List<ProfileStep>();
            bool alongX = p.Span == SpanDirection.WestEast;
            int n = Math.Max(1, (int)Math.Ceiling((b0 - a0) / Step));
            double d = (b0 - a0) / n, st = alongX ? w.Start.X : w.Start.Y;
            if (!(d > 1e-9)) return (0, 0, new LineLoad());
            var lb = Enumerable.Range(0, n).Select(i => new PointLoad()).ToArray();
            var width = new double[n];
            foreach (var g in got)
            {
                double len = g.ga - g.fa;
                if (len <= 1e-12) continue;
                for (int i = 0; i < n; i++)
                {
                    double x0 = a0 + i * d, o = Math.Min(x0 + d, g.ga) - Math.Max(x0, g.fa);
                    if (o <= 0) continue;
                    lb[i] = lb[i] + g.total.Times(o / len);
                    width[i] += g.ov * o / d;
                }
            }
            LineLoad most = null;
            var steps = new List<ProfileStep>();
            for (int i = 0; i < n; i++)
            {
                var q = new LineLoad { Dead = lb[i].Dead / d, Live = lb[i].Live / d, RoofLive = lb[i].RoofLive / d, Snow = lb[i].Snow / d, Wind = lb[i].Wind / d };
                most = pick(most, q);
                double x0 = a0 + i * d, x1 = x0 + d;
                steps.Add(new ProfileStep { A = Math.Min(Math.Abs(x0 - st), Math.Abs(x1 - st)), B = Math.Max(Math.Abs(x0 - st), Math.Abs(x1 - st)), Load = q });
                wsteps.Add(new ProfileStep { A = steps[steps.Count - 1].A, B = steps[steps.Count - 1].B, Load = new LineLoad { Dead = width[i] } });
            }
            profile = LoadProfile.Of(steps, pick);
            widths = LoadProfile.Of(wsteps, LineLoad.Max);
            double hi = width.Max();
            return (hi > 1e-9 ? width.Min() : 0, hi > 1e-9 ? hi : 0, most ?? new LineLoad());
        }

        /// <summary>
        /// The wind across a tributary strip (plf, + down): the pressure taken at points <see cref="Step"/> apart from <paramref name="f"/> to
        /// <paramref name="g"/> across the span, at <paramref name="s"/> along the line.
        /// </summary>
        private static double WindAcross(RoofWindCase wind, bool alongX, double s, double f, double g)
        {
            if (wind?.PressureAt == null || g - f <= 0) return 0;
            int n = Math.Max(1, (int)Math.Ceiling((g - f) / Step));
            double d = (g - f) / n, sum = 0;
            for (int k = 0; k < n; k++)
            {
                double c = f + (k + 0.5) * d;
                sum += (alongX ? wind.PressureAt(c, s) : wind.PressureAt(s, c)) * d;
            }
            return sum;
        }

        /// <summary>How long two walls run on the same line together (ft); 0 when they are not on one line.</summary>
        private static double Overlap(Wall a, Wall b)
        {
            if (b.Direction == WallDirection.NotOrthogonal) return 0;
            var (o0, o1) = OverlapAlong(new Line { Id = b.Id, Start = b.Start, End = b.End, Dir = b.Direction }, a.Start, a.End, a.Direction);
            return Math.Max(0, o1 - o0);
        }

        /// <summary>Where a segment on the same line overlaps a bearing line, along it from its start (ft); (0, 0) when it does not.</summary>
        private static (double a, double b) OverlapAlong(Line l, Point2 s, Point2 e, WallDirection d)
        {
            if (d == WallDirection.NotOrthogonal || l.Dir != d) return (0, 0);
            bool we = d == WallDirection.WestEast;
            if (Math.Abs(we ? s.Y - l.Start.Y : s.X - l.Start.X) > (l.IsBeam ? Bearing : Tol)) return (0, 0);
            double l0 = we ? Math.Min(l.Start.X, l.End.X) : Math.Min(l.Start.Y, l.End.Y), l1 = we ? Math.Max(l.Start.X, l.End.X) : Math.Max(l.Start.Y, l.End.Y);
            double a0 = we ? Math.Min(s.X, e.X) : Math.Min(s.Y, e.Y), a1 = we ? Math.Max(s.X, e.X) : Math.Max(s.Y, e.Y);
            double lo = Math.Max(l0, a0), hi = Math.Min(l1, a1);
            if (hi - lo <= 0) return (0, 0);
            // measured from the line's start, whichever way it was drawn
            double st = we ? l.Start.X : l.Start.Y;
            double x0 = Math.Abs(lo - st), x1 = Math.Abs(hi - st);
            return (Math.Min(x0, x1), Math.Max(x0, x1));
        }

        /// <summary>How far along a line from its start a point is (ft, its projection, kept on the line).</summary>
        private static double Along(Line l, Point2 p)
        {
            double len = l.Length;
            if (len < 1e-9) return 0;
            double t = ((p.X - l.Start.X) * (l.End.X - l.Start.X) + (p.Y - l.Start.Y) * (l.End.Y - l.Start.Y)) / len;
            return Math.Max(0, Math.Min(len, t));
        }

        private static double Dist(Point2 a, Point2 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static double DistanceToSegment(Point2 p, Point2 a, Point2 b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
            if (len2 < 1e-12) return Dist(p, a);
            double t = Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
            return Dist(p, new Point2(a.X + t * dx, a.Y + t * dy));
        }
    }
}
