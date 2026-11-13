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
    }
}
