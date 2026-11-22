using System;
using System.Linq;
using NDS_WoodLibrary.NDS2018;
using BuildingModel.Geometry;
using BuildingModel.Model;
using BuildingModel.Serialization;
using LoadManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LoadManager.Tests
{
    /// <summary>
    /// The gravity load path against hand calculations. A 30 ft (W-E) × 20 ft (S-N) plate: on Auto its framing spans the
    /// shorter way, S-N, so it bears on the W-E walls; an interior W-E wall at y = 12 ft.
    /// </summary>
    [TestClass]
    public class GravityLoadPathTests
    {
        private const double Tol = 1e-9;
        /// <summary>The floor deck (ft): a wall stops at the deck's underside of the level over it (BuildingModel docs/HEIGHTS-RULES.md H1, 2026-11-17).</summary>
        private const double Deck = 0.75 / 12;

        /// <summary>The level's joists' or flat-roof rafters' own weight (psf), added to the dead load entered (owner 2026-11-12).</summary>
        private static double F(Building b, Level lv) => FramingWeight.PsfOn(b, lv);

        private static Building OneStory(out Level l2, out Wall s, out Wall i, out Wall n, out Wall w, double interiorTo = 30)
        {
            var b = Building.New("One");
            b.Roof.Overhang = 0;
            l2 = b.AddLevel("Level 2", 10);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            s = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            n = b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            w = b.AddWall(b.Ground, l2, 0, 0, 0, 20);
            b.AddWall(b.Ground, l2, 30, 0, 30, 20);
            i = b.AddWall(b.Ground, l2, 0, 12, interiorTo, 12);
            return b;
        }

        [TestMethod]
        public void OneStory_TributaryWidths()
        {
            var b = OneStory(out var l2, out var s, out var i, out var n, out var w);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15, RoofLive = 20 });
            double D = 15 + F(b, l2);                                  // with the rafters' own weight
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            var rs = r[GravityLoadPath.Key(s.Id, l2.Id)];
            Assert.AreEqual(6, rs.TributaryMax, Tol);                  // 12 / 2 (the edge is on the wall)
            Assert.AreEqual(6 * D, rs.Load.Dead, Tol);
            Assert.AreEqual(120, rs.Load.RoofLive, Tol);
            Assert.AreEqual(10, r[GravityLoadPath.Key(i.Id, l2.Id)].TributaryMax, Tol);   // 6 + 4
            Assert.AreEqual(10 * D, r[GravityLoadPath.Key(i.Id, l2.Id)].Load.Dead, Tol);
            Assert.AreEqual(80, r[GravityLoadPath.Key(n.Id, l2.Id)].Load.RoofLive, Tol);  // 4 × 20
            Assert.AreEqual(1 * D, r[GravityLoadPath.Key(w.Id, l2.Id)].Load.Dead, Tol);      // along the framing: the edge rafter, half of 24 in. (owner 2026-11-11)
            Assert.IsTrue(r.Values.All(x => x.Notes.Count == 0));
        }

        /// <summary>
        /// Trusses by others (BuildingModel HEIGHTS-RULES H7): each bears at its two ends only, so the wall under them at y = 12
        /// carries none of the plate; the end walls each half the 20 ft span, 10 ft.
        /// </summary>
        [TestMethod]
        public void Trusses_PassOverAnInteriorWall_TheEndsTakeIt()
        {
            var b = OneStory(out var l2, out var s, out var i, out var n, out var w);
            var d = b.Diaphragms.Single(x => x.LevelId == l2.Id);
            d.System = FloorSystem.Trusses; d.DepthIn = 24;
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15, RoofLive = 20 });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.IsFalse(r.TryGetValue(GravityLoadPath.Key(i.Id, l2.Id), out var ri) && Math.Abs(ri.Load.RoofLive) > Tol, "the interior wall: none");
            Assert.AreEqual(10, r[GravityLoadPath.Key(s.Id, l2.Id)].TributaryMax, Tol);
            Assert.AreEqual(200, r[GravityLoadPath.Key(s.Id, l2.Id)].Load.RoofLive, Tol);   // 10 × 20
            Assert.AreEqual(200, r[GravityLoadPath.Key(n.Id, l2.Id)].Load.RoofLive, Tol);
        }

        [TestMethod]
        public void PartialInteriorWall_TributaryVariesAlongTheWall()
        {
            var b = OneStory(out var l2, out var s, out _, out _, out _, interiorTo: 15);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15 });
            var rs = GravityLoadPath.Run(b, LoadSection.Read(b))[GravityLoadPath.Key(s.Id, l2.Id)];
            Assert.AreEqual(6, rs.TributaryMin, Tol);                  // under the interior wall
            Assert.AreEqual(10, rs.TributaryMax, Tol);                 // past its end: half of 20
            Assert.AreEqual(10 * (15 + F(b, l2)), rs.Load.Dead, Tol);  // the most along the wall (the rafters' weight in)
        }

        [TestMethod]
        public void SpanSetByHand_TurnsTheBearingWalls()
        {
            var b = OneStory(out var l2, out var s, out _, out _, out var w);
            BuildingModel.Edits.BuildingEdits.SetDiaphragmSpan(b, b.Diaphragms.Single().Id, SpanDirection.WestEast);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10 });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.AreEqual(1 * (10 + F(b, l2)), r[GravityLoadPath.Key(s.Id, l2.Id)].Load.Dead, Tol);      // along it now: the edge rafter, 1 ft × (10 + its weight)
            Assert.AreEqual(15 * (10 + F(b, l2)), r[GravityLoadPath.Key(w.Id, l2.Id)].Load.Dead, Tol);      // 30 / 2 × (10 + F)
        }

        /// <summary>
        /// Two stories: Level 2 (10 ft) D 12, L 40; roof (19 ft) D 15, Lr 20, S 30; walls 10 psf. The interior wall is on
        /// the first story only. Roof on S2: tributary 10 → D 150, Lr 200, S 300. S1: floor 6 ft → D 72, L 240; plus S2 and
        /// its weight 10 × 9 = 90 → D 312, L 240, Lr 200, S 300. The joists' and rafters' own weight (F2, Fr psf) is added to
        /// each level's D (owner 2026-11-12).
        /// </summary>
        [TestMethod]
        public void TwoStories_WallsAboveComeDown()
        {
            var b = Building.New("Two");
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 19);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var s1 = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            var n1 = b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            var i1 = b.AddWall(b.Ground, l2, 0, 12, 30, 12);
            var s2 = b.AddWall(l2, rf, 0, 0, 30, 0);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 12, Live = 40 });
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 15, RoofLive = 20, Snow = 30 });
            LoadSection.SetWallDead(b, 10);
            double D2 = 12 + F(b, l2), Dr = 15 + F(b, rf);
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));

            var top = r[GravityLoadPath.Key(s2.Id, rf.Id)].Load;
            Assert.AreEqual(10 * Dr, top.Dead, Tol); Assert.AreEqual(200, top.RoofLive, Tol); Assert.AreEqual(300, top.Snow, Tol);
            var a = r[GravityLoadPath.Key(s1.Id, l2.Id)];
            Assert.AreEqual(6 * D2, a.FromLevel.Dead, Tol);
            Assert.AreEqual(6 * D2 + 10 * Dr + 10 * (9 - Deck), a.Load.Dead, Tol);
            Assert.AreEqual(240, a.Load.Live, Tol);
            Assert.AreEqual(200, a.Load.RoofLive, Tol);
            Assert.AreEqual(300, a.Load.Snow, Tol);
            CollectionAssert.Contains(a.Above, s2.Id);
            Assert.AreEqual(4 * D2 + 10 * Dr + 10 * (9 - Deck), r[GravityLoadPath.Key(n1.Id, l2.Id)].Load.Dead, Tol);    // 48 + 150 + the wall (9 ft less the roof deck), with the framing
            Assert.AreEqual(400, r[GravityLoadPath.Key(i1.Id, l2.Id)].Load.Live, Tol);    // 10 ft × 40, nothing above
            Assert.AreEqual(0, r.Notes.Count);
        }

        [TestMethod]
        public void ContinuousWall_CarriesItsStoryAbove()
        {
            var b = Building.New("Two");
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 19);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var s = b.AddWall(b.Ground, rf, 0, 0, 30, 0);          // ground to roof
            b.AddWall(b.Ground, l2, 0, 12, 30, 12);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 12 });
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 15 });
            LoadSection.SetWallDead(b, 10);
            double D2 = 12 + F(b, l2), Dr = 15 + F(b, rf);         // with the joists' and rafters' own weight
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.AreEqual(10 * Dr, r[GravityLoadPath.Key(s.Id, rf.Id)].Load.Dead, Tol);
            // its studs run on through the floor: the story above 9 ft, from where the one below stops (HEIGHTS-RULES H1)
            Assert.AreEqual(6 * D2 + 10 * Dr + 90, r[GravityLoadPath.Key(s.Id, l2.Id)].Load.Dead, Tol);
        }

        /// <summary>
        /// Gable, ridge W-E, 2 ft eaves: rafters span S-N, each from its 2 ft eave over the south wall to the ridge beam (owner
        /// 2026-11-15: the ridge a girder), 12 ft on plan with the wall 2 ft in: the wall takes w × 12 × 6 / 10 = 7.2 w, w at
        /// 1 ft of wall. The dead load is on the slope (owner 2026-11-12): 15 psf / cos 20° on plan, and the rafters' own weight
        /// (2x10 at 24") the same way.
        /// </summary>
        [TestMethod]
        public void GableRoof_RaftersAcrossTheRidge_WithTheEaves()
        {
            var b = OneStory(out var l2, out var s, out var i, out _, out var w);
            b.Walls.Remove(i);
            b.Roof = new Roof { Shape = RoofShape.Gable, Ridge = RidgeAxis.WestEast, Pitch = 20, Overhang = 2 };
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15 });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            var rs = r[GravityLoadPath.Key(s.Id, l2.Id)];
            double k = 1 / Math.Cos(20 * Math.PI / 180), Dr = 15 * k + F(b, l2);
            Assert.AreEqual(SpeciesInfo.WeightPlf(Species.DouglasFirLarch, "2x10") / 2 * k, F(b, l2), 1e-9, "the rafters on the slope");
            Assert.AreEqual(7.2 * Dr, rs.Load.Dead, 1e-6);
            Assert.AreEqual(7.2 * Dr, rs.FromLevelProfile.At(15).Dead, 1e-6, "a common rafter's");
            Assert.AreEqual(0, rs.Notes.Count);                        // the eave is no surprise
            // the W wall along the rafters: its edge rafter's strip, 1 ft and the 2 ft rake eave beside it, over the rafters' 24 ft
            // on plan (eave to eave), 72 sq ft, none dropped (owner 2026-11-11); the ridge beam's end and its braces' ceiling beam
            // land on it as points
            var rw = r[GravityLoadPath.Key(w.Id, l2.Id)];
            Assert.AreEqual(72 * Dr, rw.FromLevelProfile.Total().Dead, 1e-6);
            Assert.IsTrue(r.RoofPoints.Any(p => p.Source == w.Id && p.From.StartsWith("ridge beam")));
            // all 34 × 24 = 816 sq ft of the roof lands
            Assert.AreEqual(816 * Dr, r.Roof.Landings.Sum(x => x.P[0]), 1e-6);
            Assert.IsTrue(r.AreaChecks.All(x => x.Ok), string.Join("; ", r.AreaChecks));
        }

        /// <summary>
        /// The loads complete, found not ticked (owner 2026-11-21: sizes on loads not complete are blind guesses): none entered;
        /// then each missing piece named (the walls' weight, the roof's dead load and roof live or snow, the ceiling) until all are in.
        /// </summary>
        [TestMethod]
        public void LoadsComplete_FoundNotTicked_EachMissingPieceNamed()
        {
            var b = OneStory(out var l2, out _, out _, out _, out _);
            b.Roof = new Roof { Shape = RoofShape.Gable, Ridge = RidgeAxis.WestEast, Pitch = 20, Overhang = 2 };
            var m = LoadSection.Read(b).Missing(b);
            Assert.AreEqual(1, m.Count); StringAssert.Contains(m[0], "no loads are entered");
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15 });
            m = LoadSection.Read(b).Missing(b);
            Assert.IsTrue(m.Any(x => x.Contains("walls' own weight")), string.Join("; ", m));
            Assert.IsTrue(m.Any(x => x.Contains("roof live load or snow")), string.Join("; ", m));
            LoadSection.SetWallDead(b, 10);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15, RoofLive = 20 });
            LoadSection.SetCeiling(b, l2.Id, new AreaLoad { Dead = 8, Live = 10 });
            m = LoadSection.Read(b).Missing(b);
            Assert.AreEqual(0, m.Count, string.Join("; ", m));
        }

        /// <summary>
        /// A gable end's own weight (owner 2026-11-21): the walls' dead load (10 psf) over the gable's area as built, from the W
        /// wall's plate up to the roof, on the W wall; none of it with no wall weight entered.
        /// </summary>
        [TestMethod]
        public void GableEnd_ItsOwnWeight_OnTheWallUnderIt()
        {
            var b = OneStory(out var l2, out var s, out var i, out _, out var w);
            b.Walls.Remove(i);
            b.Roof = new Roof { Shape = RoofShape.Gable, Ridge = RidgeAxis.WestEast, Pitch = 20, Overhang = 2 };
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15 });
            var bare = GravityLoadPath.Run(b, LoadSection.Read(b))[GravityLoadPath.Key(w.Id, l2.Id)].FromLevelProfile.Total().Dead;
            var g = BuildingModel.Statics.Framed.Of(b).Built.Walls.Single(x => x.Id == w.Id).Gable;
            double area = 0;
            for (int k = 1; k < g.Count; k++)
                area += Math.Abs(g[k].P.Y - g[k - 1].P.Y) * ((g[k].Z - g[k].Lo) + (g[k - 1].Z - g[k - 1].Lo)) / 2;
            Assert.IsTrue(area > 20, $"a gable over the W wall: {area} sq ft");
            var ls = LoadSection.Read(b);
            ls.WallDead = 10;
            var r = GravityLoadPath.Run(b, ls);
            Assert.AreEqual(bare + 10 * area, r[GravityLoadPath.Key(w.Id, l2.Id)].FromLevelProfile.Total().Dead, 1e-6);
        }

        /// <summary>
        /// The ceiling under a gable (owner 2026-11-12): the roof level's diaphragm at the wall tops, its framing areas the ceiling
        /// joists, separate from the roof above, loaded by the Load Manager's ceiling entry (D 8, attic L 10 psf) and their own
        /// weight (2x6 at the rafters' 24"). Framed S-N: the south wall takes half of 20 ft, 10 ft of it, on top of the roof's
        /// 7.2 ft (its rafters on the wall and the ridge beam). Framed W-E: the south wall takes none of it. Turned off (a vault): none anywhere.
        /// </summary>
        [TestMethod]
        public void GableCeiling_ItsOwnDiaphragmFraming_ToTheWalls()
        {
            var b = OneStory(out var l2, out var s, out var i, out _, out var w);
            b.Walls.Remove(i);
            b.Roof = new Roof { Shape = RoofShape.Gable, Ridge = RidgeAxis.WestEast, Pitch = 20, Overhang = 2 };
            var d = b.Diaphragms.Single(x => x.LevelId == l2.Id);
            FramingAreas.Place(b, d, new Rect2(0, 0, 30, 20), SpanDirection.SouthNorth);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15 });
            double k = 1 / Math.Cos(20 * Math.PI / 180), Dr = 15 * k + F(b, l2);
            double cj = SpeciesInfo.WeightPlf(Species.DouglasFirLarch, "2x6") / 2;
            Assert.AreEqual(cj, FramingWeight.CeilingPsfOn(b, l2), 1e-12);

            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.AreEqual(7.2 * Dr, r[GravityLoadPath.Key(s.Id, l2.Id)].Load.Dead, 1e-6, "no ceiling entered: the roof alone (its rafters on the wall and the ridge beam)");
            Assert.IsTrue(r.Notes.Any(x => x.Contains("ceiling") && x.Contains("not entered")), string.Join(" | ", r.Notes));

            Assert.IsTrue(LoadSection.SetCeiling(b, l2.Id, new AreaLoad { Dead = 8, Live = 10 }));
            r = GravityLoadPath.Run(b, LoadSection.Read(b));
            var rs = r[GravityLoadPath.Key(s.Id, l2.Id)];
            Assert.AreEqual(7.2 * Dr + 10 * (8 + cj), rs.Load.Dead, 1e-6);
            Assert.AreEqual(10 * 10, rs.Load.Live, Tol);
            Assert.IsTrue(r.AreaChecks.All(x => x.Ok), string.Join("; ", r.AreaChecks));
            Assert.IsTrue(r.AreaChecks.Any(x => x.Framing == "ceiling joists S-N"));

            // the ceiling joists W-E: onto the west and east walls; the south wall only its edge joist's strip (half the 24" spacing)
            d.Framing.Clear();
            FramingAreas.Place(b, d, new Rect2(0, 0, 30, 20), SpanDirection.WestEast);
            r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.AreEqual(1 * 10, r[GravityLoadPath.Key(s.Id, l2.Id)].Load.Live, Tol);
            Assert.AreEqual(15 * 10, r[GravityLoadPath.Key(w.Id, l2.Id)].Load.Live, Tol);

            // turned off (a vault): the ceiling is not carried, and the entry is said to be unused
            b.Roof.NoCeilingJoists = true;
            r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.AreEqual(0, r[GravityLoadPath.Key(w.Id, l2.Id)].Load.Live, Tol);
            Assert.IsTrue(r.Notes.Any(x => x.Contains("turned off")), string.Join(" | ", r.Notes));
        }

        /// <summary>
        /// The joists S-N on the S wall only, nothing under their N ends: they cannot stand, so the model is not valid and
        /// nothing is calculated (owner 2026-11-10: never all of it put on the one wall).
        /// </summary>
        [TestMethod]
        public void MissingSupport_TheModelIsNotValid_NothingCalculated()
        {
            var b = Building.New("One");
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            var s = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10 });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.IsFalse(r.Calculated);
            Assert.IsTrue(r.ModelErrors.Any(e => e.Code == "JoistNotHeldUp" && e.LevelId == l2.Id));
            Assert.AreEqual(0, r.Count, "nothing calculated");
        }

        /// <summary>
        /// Owner 2026-11-12: a wall standing on the floor across its joists is a point on each joist it crosses. Level 2, 30 × 20 ft,
        /// joists S-N at 16" (x = 0, 1.33, …, 29.33, 30) on the S and N walls only; a wall on it at y = 8, W-E, 9 ft tall at 10 psf:
        /// 90 plf at its base, 2700 lb. A joist inside it takes 16" of it, 90 × 4/3 = 120 lb, 8 ft from the S wall on its 20 ft
        /// span: 72 lb on the S wall, 48 on the N. All of them: 0.6 × 2700 = 1620 on the S wall, 1080 on the N. Nothing is lost.
        /// The roof's rafters weigh Fr psf (owner 2026-11-12: always added; no roof load is entered): the wall carries 10 ft of
        /// them over x 1 to 29 (the upper W and E walls take their edge rafters), 10 Fr plf more there, 280 Fr lb in all, down
        /// onto the joists with it.
        /// </summary>
        [TestMethod]
        public void WallAcrossTheJoists_APointOnEach_TheirReactionsOnTheWalls()
        {
            var b = Building.New("Joists");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 19);
            var d = b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            FramingAreas.Place(b, d, new Rect2(0, 0, 30, 20), SpanDirection.SouthNorth);
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var s = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            var n = b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            var ww = b.AddWall(b.Ground, l2, 0, 0, 0, 20);
            var ew = b.AddWall(b.Ground, l2, 30, 0, 30, 20);
            foreach (var (x0, y0, x1, y1) in new[] { (0.0, 0.0, 30.0, 0.0), (0.0, 20.0, 30.0, 20.0), (0.0, 0.0, 0.0, 20.0), (30.0, 0.0, 30.0, 20.0) })
                b.AddWall(l2, rf, x0, y0, x1, y1);
            var odd = b.AddWall(l2, rf, 0, 8, 30, 8);                 // no wall under it at y = 8: on the joists
            LoadSection.SetWallDead(b, 10);
            // the wall 9 ft less the roof deck (it stops at its underside, HEIGHTS-RULES H1): 89.375 plf, 2681.25 lb
            double fr = FramingWeight.PsfOn(b, rf), wplf = 10 * (9 - Deck), total = 30 * wplf + 280 * fr, line = wplf + 10 * fr;
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.IsTrue(r.Calculated, string.Join(" | ", r.ModelErrors.Select(e => e.Message)));
            Assert.IsFalse(r.Notes.Any(x => x.StartsWith(odd.Id)), "carried, not lost: " + string.Join(" | ", r.Notes));
            Assert.AreEqual(total, r.OnJoists[odd.Id].carried.Total().Dead, 1e-6);
            Assert.IsTrue(r.OnJoists[odd.Id].rest.IsEmpty);

            var mid = r.Joists.Single(j => System.Math.Abs(j.Start.X - 44.0 / 3) < 1e-6);
            Assert.AreEqual(line * 4 / 3, mid.Points.Sum(p => p.Load.Dead), 1e-6, "16\" of the wall (and the rafters on it)");
            Assert.AreEqual(8, mid.Points.Single().At, 1e-6);
            Assert.AreEqual(0.6 * line * 4 / 3, mid.Supports.Single(x => x.On == s.Id).Reaction.Dead, 1e-6);
            Assert.AreEqual(0.4 * line * 4 / 3, mid.Supports.Single(x => x.On == n.Id).Reaction.Dead, 1e-6);

            double OnWall(Wall w) => r[GravityLoadPath.Key(w.Id, l2.Id)].Here.Where(p => p.Source == l2.Id).Sum(p => p.Load.Dead);
            // its ends, between the W and E walls and the joists next to them, on those walls (no joist on a wall: owner 2026-11-16)
            double ends = OnWall(ww) + OnWall(ew), onJoists = total - ends;
            Assert.IsTrue(ends > 0, "its ends on the W and E walls");
            Assert.AreEqual(total, OnWall(s) + OnWall(n) + ends, 1e-6, "all of it on the walls");
            Assert.AreEqual(0.6 * onJoists, OnWall(s), 1e-6, "0.6 of the joists' share on the S wall");
            Assert.AreEqual(0.4 * onJoists, OnWall(n), 1e-6);

            // the free bodies: the wall on the joists (I, up, from them), the joists (what stands on them down, their walls
            // up), each wall under them (I, down, from them); every one and the whole in equilibrium
            var sec = LoadSection.Read(b);
            var wb = FreeBody.Of(b, sec, r, odd.Id);
            var under = wb.Of(FreeBodyPart.Internal).Where(f => f.Other == l2.Id).ToList();
            Assert.AreEqual(total, under.Sum(f => f.Resultant(null)), 1e-6, "held up by the joists, all of it");
            Assert.IsFalse(wb.Of(FreeBodyPart.Support).Any(), "nothing left on 'nothing drawn'");
            var jb = FreeBody.Of(b, sec, r, l2.Id);
            Assert.AreEqual("joists", jb.Kind);
            Assert.AreEqual(onJoists, jb.Of(FreeBodyPart.Internal).Where(f => !f.Up).Sum(f => f.Resultant(null)), 1e-6);
            Assert.AreEqual(onJoists, jb.Of(FreeBodyPart.Internal).Where(f => f.Up).Sum(f => f.Resultant(null)), 1e-6);
            var sb = FreeBody.Of(b, sec, r, s.Id);
            Assert.AreEqual(0.6 * onJoists, sb.Of(FreeBodyPart.Internal).Where(f => f.Other == l2.Id).Sum(f => f.Resultant(null)), 1e-6);
            var g = GravityBalance.Run(b, sec, r);
            Assert.AreEqual(0, g.Problems.Count, string.Join("\n", g.Problems.Select(p => p.Message)));
            Assert.IsTrue(g.Balanced.Contains(l2.Id), "the joists in equilibrium, ΣM too");
            Assert.IsNull(g.WholeOutOfBalance);
        }

        /// <summary>
        /// A column standing on the floor's joists (owner 2026-11-18, FLOOR-FRAMING-RULES J8: "you're not bearing a colunmn on a
        /// floor or ceiling joist ... If you have a joist supporting a column, that joist needs to be changed to a beam"; it
        /// replaces the 2026-11-12 lever rule for columns). At x = 15, mid-span of the 20 ft S-N joists, carrying a roof beam's
        /// end: the model is refused (no design without a valid model). The joist line under it made a beam, S wall to N wall:
        /// the column bears on that beam, at mid-span, P/2 to each wall.
        /// </summary>
        [TestMethod]
        public void AColumnOnTheJoists_Refused_OnTheBeamUnderIt_HalfToEachWall()
        {
            var b = Building.New("Post");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 19);
            var d = b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            FramingAreas.Place(b, d, new Rect2(0, 0, 30, 20), SpanDirection.SouthNorth);
            var dr = b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            FramingAreas.Place(b, dr, new Rect2(0, 0, 30, 20), SpanDirection.WestEast);
            var s = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            var n = b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddWall(b.Ground, l2, 0, 0, 0, 20);
            b.AddWall(b.Ground, l2, 30, 0, 30, 20);
            foreach (var (x0, y0, x1, y1) in new[] { (0.0, 0.0, 30.0, 0.0), (0.0, 20.0, 30.0, 20.0), (0.0, 0.0, 0.0, 20.0), (30.0, 0.0, 30.0, 20.0) })
                b.AddWall(l2, rf, x0, y0, x1, y1);
            var c = b.AddColumn(l2, rf, 15, 10);
            b.AddBeam(rf, 15, 0, 15, 10);
            b.AddBeam(rf, 15, 10, 15, 20);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 10 });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.IsFalse(r.Calculated, "a column on the joists: the model is refused");
            Assert.IsTrue(r.ModelErrors.Any(e => e.Code == "ColumnNotHeld" && e.Message.Contains("never bears on a joist")), string.Join(" | ", r.ModelErrors.Select(e => e.Message)));
            var under = b.AddBeam(l2, 15, 0, 15, 20);                   // the joist under it made a beam (J8)
            r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.IsTrue(r.Calculated, string.Join(" | ", r.ModelErrors.Select(e => e.Message)));
            var cl = r.Columns[c.Id];
            double P = cl.Load.Dead;
            Assert.IsTrue(P > 0);
            Assert.AreEqual(under.Id, cl.BaseOn, "on the beam");
            Assert.IsFalse(r.Joists.Any(j => j.Points.Any()), "no joist carries it");
            var rb = r.Beams[under.Id];
            Assert.IsTrue(rb.StartReaction.Dead >= P / 2 - 1e-6 && rb.EndReaction.Dead >= P / 2 - 1e-6, $"P/2 = {P / 2} at each end at least (with the floor's own load): {rb.StartReaction.Dead}, {rb.EndReaction.Dead}");
            Assert.AreEqual(rb.StartReaction.Dead, rb.EndReaction.Dead, 1e-6, "symmetric: P at mid-span");
            var g = GravityBalance.Run(b, LoadSection.Read(b), r);
            Assert.AreEqual(0, g.Problems.Count, string.Join("\n", g.Problems.Select(p => p.Message)));
        }

        // ------------------------------------------------------------------ beams and columns

        /// <summary>A flat-roofed one story, 30 (W-E) × 20 (S-N), framing S-N, the S and N walls; a beam along y = 10.</summary>
        private static Building BeamStory(out Level l2, out Wall s, out Beam bm)
        {
            var b = Building.New("Beam");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            l2 = b.AddLevel("Level 2", 10);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            s = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            bm = b.AddBeam(l2, 0, 10, 30, 10);
            return b;
        }

        /// <summary>
        /// D 10, Lr 20 psf; the beam takes 5 + 5 = 10 ft: 100 and 200 plf over 30 ft, so each end 1500 and 3000 lb, onto a
        /// post to the foundation. The S wall takes 5 ft: D 50. With the rafters' own weight, D = 10 + F (owner 2026-11-12).
        /// </summary>
        [TestMethod]
        public void Beam_OnColumns_ToTheFoundation()
        {
            var b = BeamStory(out var l2, out var s, out var bm);
            var c1 = b.AddColumn(b.Ground, l2, 0, 10);
            var c2 = b.AddColumn(b.Ground, l2, 30, 10);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10, RoofLive = 20 });
            double D = 10 + F(b, l2);
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            var rb = r.Beams[bm.Id];
            Assert.AreEqual(10, rb.TributaryMax, Tol);
            Assert.AreEqual(150 * D, rb.StartReaction.Dead, Tol);
            Assert.AreEqual(3000, rb.EndReaction.RoofLive, Tol);
            Assert.AreEqual(c1.Id, rb.StartOn);
            Assert.AreEqual(c2.Id, rb.EndOn);
            Assert.AreEqual(150 * D, r.Columns[c1.Id].Load.Dead, Tol);
            Assert.AreEqual(3000, r.Columns[c2.Id].Load.RoofLive, Tol);
            Assert.AreEqual("the foundation", r.Columns[c1.Id].BaseOn);
            Assert.AreEqual(5 * D, r[GravityLoadPath.Key(s.Id, l2.Id)].Load.Dead, Tol);
            Assert.AreEqual(0, rb.Notes.Count);
        }

        /// <summary>
        /// The same beam on the W and E walls: each wall gets its end as a concentrated load 10 ft along it. Each wall takes its edge
        /// rafter (1 ft, owner 2026-11-11), so the beam carries 100 plf over 1 to 29 ft: 1400 lb each end; with the rafters' own
        /// weight, 10 ft × (10 + F) psf over 28 ft / 2 (owner 2026-11-12).
        /// </summary>
        [TestMethod]
        public void Beam_OnWalls_ConcentratedLoads()
        {
            var b = BeamStory(out var l2, out _, out var bm);
            var w = b.AddWall(b.Ground, l2, 0, 0, 0, 20);
            var e = b.AddWall(b.Ground, l2, 30, 0, 30, 20);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10 });
            double D = 10 + F(b, l2);
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            var pw = r[GravityLoadPath.Key(w.Id, l2.Id)].Points.Single();
            Assert.AreEqual(bm.Id, pw.From);
            Assert.AreEqual(10, pw.At, Tol);
            Assert.AreEqual(140 * D, pw.Load.Dead, 1e-6);                                   // 10 D plf over 1 to 29 ft: the end walls take their edge rafters
            Assert.AreEqual(1 * D, r[GravityLoadPath.Key(w.Id, l2.Id)].Load.Dead, 1e-6);   // the framing runs along it: its edge rafter, 1 ft
            Assert.AreEqual(140 * D, r[GravityLoadPath.Key(e.Id, l2.Id)].Points.Single().Load.Dead, 1e-6);
        }

        /// <summary>
        /// Two stories (10 and 20 ft). Roof D 10, Lr 20; Level 2 D 10, L 40; walls 10 psf. On the roof the interior wall I
        /// (x 10 to 20, y = 10) takes 10 ft: D 100, Lr 200 plf. It stands on the beam at Level 2 (y = 10, 30 ft, on posts):
        /// the beam takes 10 ft of floor (D 100, L 400 plf) and I over 10 ft in the middle (D 100 + 10 × 10 = 200, Lr 200).
        /// Each end: D 100 × 15 + 200 × 10 / 2 = 2500, L 400 × 15 = 6000, Lr 200 × 10 / 2 = 1000. The S wall at Level 2: floor
        /// 5 ft (D 50, L 200) plus the S wall above (D 100, Lr 200) and its weight (100): D 250, L 200, Lr 200. The joists' and
        /// rafters' own weight is added to each level's D (Dr = 10 + Fr, D2 = 10 + F2; owner 2026-11-12).
        /// </summary>
        [TestMethod]
        public void WallOnABeam_TwoStories()
        {
            var b = Building.New("Two");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 20);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var s1 = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddWall(l2, rf, 0, 0, 30, 0);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            var i = b.AddWall(l2, rf, 10, 10, 20, 10);
            var bm = b.AddBeam(l2, 0, 10, 30, 10);
            var c1 = b.AddColumn(b.Ground, l2, 0, 10);
            b.AddColumn(b.Ground, l2, 30, 10);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 10, RoofLive = 20 });
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10, Live = 40 });
            LoadSection.SetWallDead(b, 10);
            double Dr = 10 + F(b, rf), D2 = 10 + F(b, l2);
            double wall = 10 * (10 - Deck);   // a wall's own, 10 psf to the deck's underside over it (HEIGHTS-RULES H1)
            double end = 15 * 10 * D2 + (10 * Dr + wall) * 10 / 2;         // the floor's 10 ft over 30 ft, and I over 10 ft, half each end
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));

            Assert.AreEqual(10 * Dr, r[GravityLoadPath.Key(i.Id, rf.Id)].Load.Dead, Tol);
            var rb = r.Beams[bm.Id];
            var p = rb.Partials.Single();
            Assert.AreEqual(i.Id, p.From);
            Assert.AreEqual(10, p.A, Tol);
            Assert.AreEqual(20, p.B, Tol);
            Assert.AreEqual(10 * Dr + wall, p.Load.Dead, Tol);
            Assert.AreEqual(end, rb.StartReaction.Dead, Tol);
            Assert.AreEqual(end, rb.EndReaction.Dead, Tol);
            Assert.AreEqual(6000, rb.StartReaction.Live, Tol);
            Assert.AreEqual(1000, rb.EndReaction.RoofLive, Tol);
            var col = r.Columns[c1.Id];
            Assert.AreEqual(end, col.Load.Dead, Tol);
            Assert.AreEqual(6000, col.Load.Live, Tol);
            Assert.AreEqual(1000, col.Load.RoofLive, Tol);
            var rs = r[GravityLoadPath.Key(s1.Id, l2.Id)];
            Assert.AreEqual(5 * D2 + 10 * Dr + wall, rs.Load.Dead, Tol);
            Assert.AreEqual(200, rs.Load.Live, Tol);
            Assert.AreEqual(200, rs.Load.RoofLive, Tol);
            Assert.IsFalse(r.Notes.Any(x => x.StartsWith(i.Id)));       // it stands on the beam

            // the foundation: S1 brings its top load and its own weight (10 psf × 10 ft): D 350, L 200, Lr 200 plf; the most in
            // ASD is D + L + Lr (IBC 16-1) = 750 plf (ASCE 4a: 350 + 150 + 150 = 650). C1: 2500 + 6000 + 1000 = 9500 lb.
            var fs = r.Foundation.Single(x => x.Id == s1.Id);
            Assert.IsTrue(fs.IsWall);
            Assert.AreEqual(5 * D2 + 10 * Dr + 2 * wall, fs.Line.Dead, Tol);
            Assert.AreEqual(200, fs.Line.Live, Tol);
            var most = LoadCombinations.Largest(fs.Line).Value;
            Assert.AreEqual("D + L + Lr", most.combination.Name);
            Assert.AreEqual(5 * D2 + 10 * Dr + 2 * wall + 200 + 200, most.total, Tol);
            var fc = r.Foundation.Single(x => x.Id == c1.Id);
            Assert.IsFalse(fc.IsWall);
            Assert.AreEqual(end + 6000 + 1000, LoadCombinations.Largest(fc.Point).Value.total, Tol);
            Assert.AreEqual(2, r.Foundation.Count(x => x.IsWall));     // S1 and N1 on the ground
            Assert.AreEqual(2, r.Foundation.Count(x => !x.IsWall));    // C1 and C2
        }

        /// <summary>
        /// A beam (y = 10, x 0 to 15) from the W wall into a girder (x = 15, y 0 to 20) on the S and N walls. D 10, the
        /// framing S-N at 24 in. (Level 2 is the roof: the rafter spacing). The beam takes 10 ft, 100 plf, but not over its
        /// first foot: the W wall takes its edge rafter there (owner 2026-11-11). So 1400 lb with its resultant at 8 ft: 1400 × 8
        /// / 15 = 746.67 at the girder, 653.33 at the wall; the girder takes nothing off the beam it carries (owner 2026-11-10: a
        /// girder is a primary member). It runs along the framing, so it carries the strip 1 ft each side of it where the walls
        /// would have it: west of it outside the beam's 5 to 15 ft (10 sq ft), all of the east side (20 sq ft): 300 lb. So
        /// 373.33 + 150 = 523.33 to each wall. With the rafters' own weight every dead value is × (10 + F) / 10 (owner 2026-11-12).
        /// </summary>
        [TestMethod]
        public void Beam_IntoAGirder()
        {
            var b = BeamStory(out var l2, out var s, out var unused);
            b.Beams.Remove(unused);
            var w = b.AddWall(b.Ground, l2, 0, 0, 0, 20);
            var g = b.AddBeam(l2, 15, 0, 15, 20);
            var bm = b.AddBeam(l2, 0, 10, 15, 10);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10 });
            double k = (10 + F(b, l2)) / 10;
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.AreEqual(24, b.Defaults.RafterSpacing, Tol);
            Assert.AreEqual(1400.0 * 8 / 15 * k, r.Beams[bm.Id].EndReaction.Dead, 1e-6, "the girder takes nothing off the beam");
            Assert.AreEqual(g.Id, r.Beams[bm.Id].EndOn);
            Assert.AreEqual(w.Id, r.Beams[bm.Id].StartOn);
            Assert.AreEqual(20 * k, r.Beams[g.Id].FromLevel.Dead, 1e-6);      // its strip, 2 ft × 10 psf (and the rafters) where the walls had it
            Assert.AreEqual(2, r.Beams[g.Id].TributaryMax, 1e-6);
            Assert.AreEqual(1, r.Beams[g.Id].TributaryMin, 1e-6, "beside the beam: the east side only");
            Assert.AreEqual(10, r.Beams[g.Id].Points.Single().At, Tol);
            Assert.AreEqual((1400.0 * 4 / 15 + 150) * k, r.Beams[g.Id].StartReaction.Dead, 1e-6);
            var ps = r[GravityLoadPath.Key(s.Id, l2.Id)].Points.Single();
            Assert.AreEqual(g.Id, ps.From);
            Assert.AreEqual(15, ps.At, Tol);
            Assert.AreEqual((1400.0 * 4 / 15 + 150) * k, ps.Load.Dead, 1e-6);
            Assert.AreEqual(1400.0 * 7 / 15 * k, r[GravityLoadPath.Key(w.Id, l2.Id)].Points.Single().Load.Dead, 1e-6);
        }

        /// <summary>A roof beam's 1400 lb end (100 plf over 28 ft: the end walls take their edge rafters) on the W wall upstairs comes down to the W wall under it, at the same place.</summary>
        [TestMethod]
        public void ConcentratedLoad_ComesDownTheWallUnder()
        {
            var b = Building.New("Post");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 20);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var w1 = b.AddWall(b.Ground, l2, 0, 0, 0, 20);
            b.AddWall(b.Ground, l2, 0, 0, 30, 0);                      // Level 2's joists S-N bear on the S and N walls
            b.AddWall(b.Ground, l2, 30, 0, 30, 20);                    // under the upper E wall, along the joists (owner 2026-11-12: a bearing wall along them needs support)
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddWall(l2, rf, 0, 0, 0, 20);
            b.AddWall(l2, rf, 30, 0, 30, 20);
            b.AddWall(l2, rf, 0, 0, 30, 0);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            var bm = b.AddBeam(rf, 0, 10, 30, 10);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 10 });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            var p = r[GravityLoadPath.Key(w1.Id, l2.Id)].Points.Single();
            Assert.IsTrue(p.From.StartsWith(bm.Id + " via "));
            Assert.AreEqual(10, p.At, Tol);
            Assert.AreEqual(140 * (10 + F(b, rf)), p.Load.Dead, 1e-6);  // the upper W and E walls take their edge rafters: 10 ft × (10 + the rafters' weight) over 28 ft
        }

        /// <summary>
        /// The roof framing spans W-E onto the upper W and E walls and a roof beam at x = 15 (S-N, on the upper S and N walls):
        /// the beam takes 15 ft, D 10 → 150 plf; the upper S and N walls take their edge rafters (1 ft each, owner 2026-11-11), so it
        /// carries it over 1 to 19 ft: 1350 lb each end. Under the upper S wall are two walls meeting at
        /// x = 15: the 1350 lb goes to one of them, not both.
        /// </summary>
        [TestMethod]
        public void ConcentratedLoad_AtAJointBelow_GoesToOneWall()
        {
            var b = Building.New("Joint");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 20);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            var d = b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            BuildingModel.Edits.BuildingEdits.SetDiaphragmSpan(b, d.Id, SpanDirection.WestEast);
            var sa = b.AddWall(b.Ground, l2, 0, 0, 15, 0);
            var sb = b.AddWall(b.Ground, l2, 15, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);                    // Level 2's joists S-N: their N ends
            b.AddWall(b.Ground, l2, 0, 0, 0, 20);                      // under the upper W and E walls, along the joists (owner 2026-11-12)
            b.AddWall(b.Ground, l2, 30, 0, 30, 20);
            b.AddWall(l2, rf, 0, 0, 30, 0);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            b.AddWall(l2, rf, 0, 0, 0, 20);
            b.AddWall(l2, rf, 30, 0, 30, 20);
            var bm = b.AddBeam(rf, 15, 0, 15, 20);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 10 });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            double end = 135 * (10 + F(b, rf));                               // the S and N walls take their edge rafters: 15 ft × (10 + the rafters' weight) over 18 ft
            Assert.AreEqual(end, r.Beams[bm.Id].StartReaction.Dead, 1e-6);
            var below = r[GravityLoadPath.Key(sa.Id, l2.Id)].Points.Concat(r[GravityLoadPath.Key(sb.Id, l2.Id)].Points).ToList();
            Assert.AreEqual(1, below.Count);
            Assert.AreEqual(end, below[0].Load.Dead, 1e-6);
            Assert.IsTrue(below[0].From.StartsWith(bm.Id + " via "));
        }

        /// <summary>
        /// A load entered by hand on the upper S wall (D 1000 plf) goes on down: the S wall under it takes 5 ft of floor
        /// (D 10 → 50) plus 1000 and the upper wall's weight (10 psf × 10 ft = 100): D 1150; at the foundation plus its own 100: D 1250.
        /// The joists' own weight over the 5 ft adds 5 F (owner 2026-11-12); the roof's rafters are inside the 1000 entered.
        /// </summary>
        [TestMethod]
        public void HandEnteredLoad_GoesOnDown()
        {
            var b = Building.New("Entered");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 20);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var s1 = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddBeam(l2, 0, 10, 30, 10);
            b.AddColumn(b.Ground, l2, 0, 10);   // the beam on posts (a beam on nothing is a model error)
            b.AddColumn(b.Ground, l2, 30, 10);
            var s2 = b.AddWall(l2, rf, 0, 0, 30, 0);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10 });
            LoadSection.SetWallDead(b, 10);
            LoadSection.SetWallTop(b, s2.Id, rf.Id, new LineLoad { Dead = 1000 });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.IsTrue(r[GravityLoadPath.Key(s2.Id, rf.Id)].Entered);
            var rs = r[GravityLoadPath.Key(s1.Id, l2.Id)];
            Assert.IsFalse(rs.Entered);
            // 1000 entered, S2's own 10 psf to the roof deck's underside, 5 ft of floor at 10 psf (HEIGHTS-RULES H1)
            Assert.AreEqual(1000 + 10 * (10 - Deck) + 50 + 5 * F(b, l2), rs.Load.Dead, Tol);
            Assert.AreEqual(1000 + 20 * (10 - Deck) + 50 + 5 * F(b, l2), r.Foundation.Single(f => f.Id == s1.Id).Line.Dead, Tol);
        }

        // ------------------------------------------------------------------ load zones

        /// <summary>
        /// The one story (framing S-N; S wall at y = 0, interior wall at y = 12, N at 20), D 15, L 40; a deck zone over x 0 to 10,
        /// D 15, L 60. The S wall's strip is y 0 to 6: in the deck L 60 × 6 = 360 (else 240), so the most is 360; the interior
        /// wall's strip y 6 to 16: L 60 × 10 = 600. Both meet the deck.
        /// </summary>
        [TestMethod]
        public void Zone_ReplacesTheLevelsLoadsWhereItIs()
        {
            var b = OneStory(out var l2, out var s, out var i, out var n, out _);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15, Live = 40 });
            Assert.IsTrue(LoadSection.SetZones(b, new[] { new LoadZone { LevelId = l2.Id, Name = "Deck", X0 = 10, Y0 = 20, X1 = 0, Y1 = 0, Load = new AreaLoad { Dead = 15, Live = 60 } } }));
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            var rs = r[GravityLoadPath.Key(s.Id, l2.Id)];
            Assert.AreEqual(360, rs.Load.Live, Tol);
            Assert.AreEqual(6 * (15 + F(b, l2)), rs.Load.Dead, Tol);       // D 15 in and out of the deck, with the rafters' own weight
            CollectionAssert.AreEqual(new[] { "Deck" }, rs.Zones);
            Assert.AreEqual(600, r[GravityLoadPath.Key(i.Id, l2.Id)].Load.Live, Tol);
            Assert.AreEqual(4 * 60, r[GravityLoadPath.Key(n.Id, l2.Id)].Load.Live, Tol);
        }

        /// <summary>
        /// A corridor zone along the S wall, y 0 to 3 over the whole length, L 100 (D 15): the S wall's strip y 0 to 6 is half in it,
        /// L 3 × 100 + 3 × 40 = 420; the interior wall's strip (y 6 to 16) does not reach it: L 400, no zone.
        /// </summary>
        /// <summary>
        /// An area use (owner 2026-11-10): the floor's part from the S wall to the interior wall (y 0 to 12, joists S-N) is its
        /// own framing area named Corridor, and the Corridor use is L 100. By hand: the S wall's strip, 6 ft of corridor:
        /// L 600; the interior wall, 6 ft of corridor and 4 ft of the floor north of it (L 40): 600 + 160 = 760. The north
        /// wall keeps the level's 4 × 40. Picked "the level's loads", the corridor goes back to 6 × 40 = 240; picked back to
        /// "by its name", 600 again. Another use picked by hand wins over its name.
        /// </summary>
        [TestMethod]
        public void AreaUse_ByTheAreasName_ThenPickedByHand()
        {
            var b = OneStory(out var l2, out var s, out var i, out var n, out _);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15, Live = 40 });
            var d = b.Diaphragms.Single();
            var placed = FramingAreas.Place(b, d, new Rect2(0, 0, 30, 12), SpanDirection.SouthNorth);
            Assert.AreEqual(1, placed.Count);
            Assert.IsTrue(FramingAreas.SetName(b, placed, "Corridor"));
            Assert.IsTrue(LoadSection.SetUses(b, new[] { new AreaUse { Name = "corridor", Load = new AreaLoad { Dead = 15, Live = 100 } },
                                                          new AreaUse { Name = "Storage", Load = new AreaLoad { Dead = 15, Live = 125 } } }));
            double Live(Wall w) => GravityLoadPath.Run(b, LoadSection.Read(b))[GravityLoadPath.Key(w.Id, l2.Id)].Load.Live;
            Assert.AreEqual(600, Live(s), Tol, "the corridor's L 100 over the S wall's 6 ft (the use found by the area's name, any case)");
            Assert.AreEqual(760, Live(i), Tol);
            Assert.AreEqual(160, Live(n), Tol, "the level's own");

            Assert.IsTrue(LoadSection.SetAreaUse(b, placed, LoadSection.LevelsLoads));
            Assert.AreEqual(240, Live(s), Tol, "picked: the level's loads, over its name");
            Assert.IsTrue(LoadSection.SetAreaUse(b, placed, "Storage"));
            Assert.AreEqual(750, Live(s), Tol, "picked: Storage, L 125 × 6");
            Assert.IsTrue(LoadSection.SetAreaUse(b, placed, null));
            Assert.AreEqual(600, Live(s), Tol, "back to the use its name gives");
            Assert.IsFalse(LoadSection.SetAreaUse(b, placed, null), "nothing changed");
        }

        /// <summary>
        /// A hallway named apart for its loads, framed the same way as the floor round it (owner 2026-11-11): the joists run
        /// through it, S wall to the interior wall (12 ft), and its use loads its part of their span. L 40, the hallway's 100 from
        /// y 4 to 8: the S wall 0 to 6 (4 × 40 + 2 × 100 = 360), the interior wall 6 to 16 (2 × 100 + 8 × 40 = 520), the N wall 160.
        /// </summary>
        [TestMethod]
        public void AreaUse_AHallwayFramedTheSameWay_TheJoistsRunThrough()
        {
            var b = OneStory(out var l2, out var s, out var i, out var n, out _);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15, Live = 40 });
            var d = b.Diaphragms.Single();
            var hall = FramingAreas.Place(b, d, new Rect2(0, 4, 30, 8), SpanDirection.SouthNorth);
            Assert.AreEqual(1, hall.Count);
            Assert.IsTrue(d.Framing.Count > 1 && d.Framing.All(a => a.Span == SpanDirection.SouthNorth));
            FramingAreas.SetName(b, hall, "Hallway");
            LoadSection.SetUses(b, new[] { new AreaUse { Name = "Hallway", Load = new AreaLoad { Dead = 15, Live = 100 } } });
            Assert.AreEqual(0, GravityLoadPath.ModelErrorsOf(b).Count, "no joist ends at the hallway's edges");
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.AreEqual(360, r[GravityLoadPath.Key(s.Id, l2.Id)].Load.Live, Tol);
            Assert.AreEqual(520, r[GravityLoadPath.Key(i.Id, l2.Id)].Load.Live, Tol);
            Assert.AreEqual(160, r[GravityLoadPath.Key(n.Id, l2.Id)].Load.Live, Tol);
        }

        [TestMethod]
        public void Zone_PartOfTheStrip()
        {
            var b = OneStory(out var l2, out var s, out var i, out _, out _);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15, Live = 40 });
            LoadSection.SetZones(b, new[] { new LoadZone { LevelId = l2.Id, Name = "Corridor", X0 = 0, Y0 = 0, X1 = 30, Y1 = 3, Load = new AreaLoad { Dead = 15, Live = 100 } } });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.AreEqual(420, r[GravityLoadPath.Key(s.Id, l2.Id)].Load.Live, Tol);
            Assert.AreEqual(6 * (15 + F(b, l2)), r[GravityLoadPath.Key(s.Id, l2.Id)].Load.Dead, Tol);
            Assert.AreEqual(400, r[GravityLoadPath.Key(i.Id, l2.Id)].Load.Live, Tol);
            Assert.AreEqual(0, r[GravityLoadPath.Key(i.Id, l2.Id)].Zones.Count);
        }

        /// <summary>
        /// A wall whose first sample point is within 0.01 ft of a zone's edge (the deck ends at x = 10, the wall runs from x = 9.87, so its first sample point is at 9.994) only touches it:
        /// it takes the level's L 40 × 10 = 400, not the deck's 600.
        /// </summary>
        [TestMethod]
        public void Zone_OnlyTouched_IsNotTaken()
        {
            var b = OneStory(out var l2, out _, out var i, out _, out _);
            b.Walls.Remove(i);
            var j = b.AddWall(b.Ground, l2, 9.87, 12, 30, 12);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Live = 40 });
            LoadSection.SetZones(b, new[] { new LoadZone { LevelId = l2.Id, Name = "Deck", X0 = 0, Y0 = 0, X1 = 10, Y1 = 20, Load = new AreaLoad { Live = 60 } } });
            var r = GravityLoadPath.Run(b, LoadSection.Read(b))[GravityLoadPath.Key(j.Id, l2.Id)];
            Assert.AreEqual(400, r.Load.Live, Tol);
            Assert.AreEqual(0, r.Zones.Count);
        }

        [TestMethod]
        public void Zones_SetRoundTripAndClear()
        {
            var b = OneStory(out var l2, out _, out _, out _, out _);
            var z = new LoadZone { LevelId = l2.Id, Name = " Deck ", X0 = 10, Y0 = 8, X1 = 2, Y1 = 1, Load = new AreaLoad { Live = 60, Dead = -5 } };
            Assert.IsTrue(LoadSection.SetZones(b, new[] { z, new LoadZone { LevelId = "nope", X1 = 1, Y1 = 1 }, new LoadZone { LevelId = l2.Id, X0 = 1, X1 = 1, Y1 = 1 } }));
            var back = LoadSection.Read(ModelFile.FromJson(ModelFile.ToJson(new ModelDocument { Building = b })).Building);
            var only = back.Zones.Single();                               // the other two: no such level, no area
            Assert.AreEqual("Deck", only.Name);
            Assert.AreEqual(2, only.X0, Tol);
            Assert.AreEqual(10, only.X1, Tol);
            Assert.AreEqual(0, only.Load.Dead, Tol);
            Assert.AreEqual(60, only.Load.Live, Tol);
            Assert.IsFalse(LoadSection.SetZones(b, new[] { z }));         // the same again
            Assert.IsTrue(LoadSection.SetZones(b, null));
            Assert.IsNull(b.GetData(LoadSection.Key));
        }

        [TestMethod]
        public void Effective_HandEnteredWins()
        {
            var b = OneStory(out var l2, out var s, out _, out _, out _);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 15 });
            double worked = 6 * (15 + F(b, l2));                            // 6 ft × (D 15 + the rafters' own weight)
            var e = GravityLoadPath.Effective(b, LoadSection.Read(b), s.Id, l2.Id, out var c);
            Assert.AreEqual(worked, e.Dead, Tol);
            Assert.AreSame(c.Load, e);
            LoadSection.SetWallTop(b, s.Id, l2.Id, new LineLoad { Dead = 500 });
            Assert.AreEqual(500, GravityLoadPath.Effective(b, LoadSection.Read(b), s.Id, l2.Id, out c).Dead, Tol);
            Assert.AreEqual(worked, c.Computed.Dead, Tol);             // still worked out, for comparison
            Assert.IsTrue(c.Entered);
            Assert.AreEqual(500, c.Load.Dead, Tol);
        }

        [TestMethod]
        public void AreaLoadsAndWallDead_SetRoundTripAndClear()
        {
            var b = OneStory(out var l2, out _, out _, out _, out _);
            Assert.IsTrue(LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 12, Live = 40 }));
            Assert.IsFalse(LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 12, Live = 40 }));
            Assert.IsFalse(LoadSection.SetLevel(b, "nope", new AreaLoad { Dead = 1 }));
            Assert.IsTrue(LoadSection.SetWallDead(b, 10));
            Assert.IsFalse(LoadSection.SetWallDead(b, 10));
            var back = ModelFile.FromJson(ModelFile.ToJson(new ModelDocument { Building = b })).Building;
            var s = LoadSection.Read(back);
            Assert.AreEqual(40, s.Level(l2.Id).Live, Tol);
            Assert.AreEqual(10, s.WallDead, Tol);
            Assert.IsTrue(LoadSection.SetLevel(b, l2.Id, null));
            Assert.IsTrue(LoadSection.SetWallDead(b, 0));
            Assert.IsNull(b.GetData(LoadSection.Key));
        }
    }
}
