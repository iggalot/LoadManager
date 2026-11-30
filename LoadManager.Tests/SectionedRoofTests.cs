using System;
using System.Linq;
using BuildingModel.Geometry;
using BuildingModel.Model;
using BuildingModel.Statics;
using LoadManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LoadManager.Tests
{
    /// <summary>
    /// A sectioned roof (owner 2026-11-12: hips, valleys, wings, dormers) carried by its own statics: no plate across a ridge,
    /// every rafter's strip down its rafters, hips and valleys onto the walls, the whole roof once, every free body balanced.
    /// </summary>
    [TestClass]
    public class SectionedRoofTests
    {
        private static Building HipBox(out Level l2)
        {
            var b = Building.New("Hip");
            b.Roof.Shape = RoofShape.Hip;
            b.Roof.Pitch = Math.Atan(0.5) * 180 / Math.PI;
            b.Roof.Overhang = 0;
            b.Roof.NoCeilingJoists = true;
            l2 = b.AddLevel("Level 2", 10);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddWall(b.Ground, l2, 0, 0, 0, 20);
            b.AddWall(b.Ground, l2, 30, 0, 30, 20);
            return b;
        }

        private static PointLoad Carried(GravityLoadPath.Result r, Level lv) =>
            r.Values.Where(w => w.LevelId == lv.Id).Select(w => w.FromLevelProfile.Total())
             .Concat(r.Beams.Values.Where(m => m.LevelId == lv.Id).Select(m => m.FromLevelProfile.Total()))
             .Concat(r.RoofPoints.Select(p => p.Load))
             .Aggregate(new PointLoad(), (a, x) => a + x);

        /// <summary>
        /// A hip roof 30 × 20 at 6:12 on its four walls, D 10 on the slope (and the rafters' weight), Lr 20: all 600 sq ft lands,
        /// the dead load on the slope (× √5 / 2), the roof live on plan; the account and every free body balance.
        /// </summary>
        [TestMethod]
        public void HipRoof_AllOfItLands_AndBalances()
        {
            var b = HipBox(out var l2);
            Assert.IsTrue(RoofFrame.IsSectioned(b));
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10, RoofLive = 20 });
            var s = LoadSection.Read(b);
            var r = GravityLoadPath.Run(b, s);
            Assert.AreEqual(0, r.ModelErrors.Count, string.Join("; ", r.ModelErrors.Select(e => e.Message)));
            Assert.IsNotNull(r.Roof);
            double k = Math.Sqrt(5) / 2, D = (10 + FramingWeight.PsfOn(b, l2) / k) * k;
            var c = Carried(r, l2);
            Assert.AreEqual(600 * D, c.Dead, 1e-6);
            Assert.AreEqual(600 * 20, c.RoofLive, 1e-6);
            Assert.IsTrue(r.RoofPoints.Count >= 4, "the hips' feet");
            var ac = r.AreaChecks.Single(a => a.LevelId == l2.Id);
            Assert.IsTrue(ac.Ok, ac.ToString());
            Assert.AreEqual(600, ac.Area, 1e-6);
            var g = GravityBalance.Run(b, s, r);
            Assert.AreEqual(0, g.Problems.Count, string.Join("\n", g.Problems.Select(p => p.Message)));
            Assert.IsNull(g.WholeOutOfBalance, g.WholeOutOfBalance);
        }

        /// <summary>The uplift pass: a wind of 10 psf up all over the hip roof reaches the walls, all 6000 lb of it.</summary>
        [TestMethod]
        public void HipRoof_TheUpliftPassCarriesTheWind()
        {
            var b = HipBox(out var l2);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10 });
            var r = GravityLoadPath.Uplift(b, LoadSection.Read(b), new RoofWindCase { Name = "up", PressureAt = (x, y) => -10 });
            Assert.AreEqual(-6000, Carried(r, l2).Wind, 1e-6);
        }

        /// <summary>
        /// Owner 2026-11-30: a roof brace in an attic lands on the attic's floor; where that is a floor system by others its
        /// load is allocated to it (a point, where it lands, for the truss maker) and traced on down: the truss's reactions on
        /// its walls. A gable 40 x 30 with no wall inside, its attic floor trusses: every brace's load allocated, none lost,
        /// every free body balanced.
        /// </summary>
        [TestMethod]
        public void AtticBraces_AllocatedToTheTrussFloor_AndTracedDown()
        {
            var b = Building.New("Attic");
            b.Roof.Shape = RoofShape.Gable; b.Roof.Pitch = Math.Atan(0.5) * 180 / Math.PI; b.Roof.Ridge = RidgeAxis.WestEast; b.Roof.Overhang = 1;
            var l2 = b.AddLevel("Level 2", 10);
            var d = b.AddDiaphragm(l2, new Rect2(0, 0, 40, 30));
            d.Use = DiaphragmUse.Floor; d.System = FloorSystem.Trusses;
            b.AddWall(b.Ground, l2, 0, 0, 40, 0);
            b.AddWall(b.Ground, l2, 40, 0, 40, 30);
            b.AddWall(b.Ground, l2, 0, 30, 40, 30);
            b.AddWall(b.Ground, l2, 0, 0, 0, 30);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10, RoofLive = 20 });
            var s = LoadSection.Read(b);
            var r = GravityLoadPath.Run(b, s);
            Assert.AreEqual(0, r.ModelErrors.Count, string.Join("; ", r.ModelErrors.Select(e => e.Message)));
            var braces = r.Roof.Members.SelectMany(m => m.Supports).Where(x => x.Kind == RoofTargetKind.Floor).ToList();
            Assert.IsTrue(braces.Count > 0, "the braces land on the attic floor");
            var al = r.Allocated.Where(a => !a.IsLine).ToList();
            foreach (var a in r.Allocated) Console.WriteLine(a);
            foreach (var n in r.Notes) Console.WriteLine(n);
            Assert.AreEqual(braces.Count, al.Count, "each brace's load allocated to the trusses");
            Assert.AreEqual(braces.Sum(x => x.R[0]), al.Sum(a => a.Total.Dead), 1e-6);
            Assert.AreEqual(braces.Sum(x => x.R[2]), al.Sum(a => a.Total.RoofLive), 1e-6);
            Assert.IsFalse(r.Notes.Any(n => n.Contains("not traced down")), string.Join("\n", r.Notes));
            // traced down: the trusses carrying them stand, their reactions on the walls
            Assert.IsTrue(r.Joists.Count > 0 && r.Joists.All(j => j.ByOthers && j.Stands));
            Assert.AreEqual(al.Sum(a => a.Total.Dead), r.Joists.Sum(j => j.Supports.Sum(x => x.Reaction.Dead)), 1e-6);
            var g = GravityBalance.Run(b, s, r);
            Assert.AreEqual(0, g.Problems.Count, string.Join("\n", g.Problems.Select(p => p.Message)));
            Assert.IsNull(g.WholeOutOfBalance, g.WholeOutOfBalance);
        }

        /// <summary>
        /// Owner 2026-11-30: "for walls, allocate it as a line load for trusses to consider". A bearing wall standing on a floor
        /// of trusses by others along them (W-E at y = 10, the trusses W-E): its base is a line on the truss under it, or shared
        /// by the two either side, listed for the maker, and those trusses' reactions go on down to the walls.
        /// </summary>
        [TestMethod]
        public void AWallAlongFloorTrusses_ALineLoadAllocated_AndTracedDown()
        {
            var b = Building.New("Trusses");
            var l2 = b.AddLevel("Level 2", 10);
            var d = b.AddDiaphragm(l2, new Rect2(0, 0, 40, 20));
            BuildingModel.Edits.BuildingEdits.SetDiaphragmSpan(b, d.Id, SpanDirection.SouthNorth);
            d.System = FloorSystem.Trusses;
            b.AddWall(b.Ground, l2, 0, 0, 40, 0);
            b.AddWall(b.Ground, l2, 0, 20, 40, 20);
            b.AddWall(b.Ground, l2, 0, 0, 0, 20);
            b.AddWall(b.Ground, l2, 40, 0, 40, 20);
            var rf = b.AddLevel("Roof", 20);
            b.AddDiaphragm(rf, new Rect2(0, 0, 40, 20));
            b.AddWall(l2, rf, 0, 0, 40, 0);
            b.AddWall(l2, rf, 0, 20, 40, 20);
            b.AddWall(l2, rf, 0, 0, 0, 20);
            b.AddWall(l2, rf, 40, 0, 40, 20);
            var w = b.AddWall(l2, rf, 20, 0, 20, 20);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 15, RoofLive = 20 });
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10, Live = 40 });
            var s = LoadSection.Read(b);
            var r = GravityLoadPath.Run(b, s);
            Assert.AreEqual(0, r.ModelErrors.Count, string.Join("; ", r.ModelErrors.Select(e => e.Message)));
            foreach (var a in r.Allocated) Console.WriteLine(a);
            foreach (var n in r.Notes) Console.WriteLine(n);
            var line = r.Allocated.Single(a => a.From == w.Id);
            Assert.IsTrue(line.IsLine && line.Along);
            Assert.AreEqual(20, Math.Abs(line.End.Y - line.Start.Y), 1e-6);
            Assert.IsTrue(line.Total.Dead > 0 && line.Total.RoofLive > 0, "the roof on the wall, and the wall's own weight");
            var on = r.Joists.Where(j => j.Lines.Any(x => x.From == w.Id)).ToList();
            Assert.IsTrue(on.Count >= 1 && on.Count <= 2 && on.All(j => j.ByOthers && j.Stands));
            Assert.AreEqual(line.Total.Dead, on.Sum(j => j.Supports.Sum(x => x.Reaction.Dead)), 1e-6);
            Assert.IsFalse(r.Notes.Any(n => n.Contains(w.Id) && n.Contains("not traced down")), string.Join("\n", r.Notes));
            var g = GravityBalance.Run(b, s, r);
            Assert.AreEqual(0, g.Problems.Count, string.Join("\n", g.Problems.Select(p => p.Message)));
        }
    }
}
