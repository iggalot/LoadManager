using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModel.Geometry;
using BuildingModel.Model;
using LoadManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LoadManager.Tests
{
    /// <summary>
    /// Each diaphragm at its own height (owner 2026-11-13, <see cref="WallTops"/>): an L whose wing's ceiling is 1 ft lower. The
    /// wing's wall is 8 ft high, so its own weight is 10 psf × 8 ft = 80 plf and its free body runs 0 to 8 ft; the main block's
    /// wall keeps 9 ft (90 plf).
    /// </summary>
    [TestClass]
    public class WallTopTests
    {
        [TestMethod]
        public void TheWingsCeilingLower_ItsWallsWeightOverItsOwnHeight()
        {
            var b = Building.New();
            var g = b.Ground;
            var top = b.AddLevel("Level 2", 9);
            b.AddDiaphragm(top, new Rect2(0, 0, 56, 28));
            b.AddDiaphragm(top, new Rect2(32, 28, 56, 52)).Offset = -1;   // its ceiling 1 ft lower
            var south = b.AddWall(g, top, 0, 0, 56, 0);
            var wing = b.AddWall(g, top, 32, 52, 56, 52);
            // the rest of the L, so every rafter is held at both ends (owner 2026-11-15)
            b.AddWall(g, top, 0, 0, 0, 28);
            b.AddWall(g, top, 0, 28, 56, 28);   // the main block's north wall, its rafters on it where the wing meets it
            b.AddWall(g, top, 56, 0, 56, 28);
            b.AddWall(g, top, 56, 28, 56, 52);
            b.AddWall(g, top, 32, 28, 32, 52);
            b.Roof = new Roof
            {
                Shape = RoofShape.Hip, Pitch = Math.Atan(0.5) * 180 / Math.PI, Ridge = RidgeAxis.WestEast, Overhang = 1.5,
                Sections = new List<RoofSection>
                {
                    new RoofSection { Name = "main", Walls = new Rect2(0, 0, 56, 28), Shape = RoofShape.Hip, Ridge = RidgeAxis.WestEast },
                    new RoofSection { Name = "wing", Walls = new Rect2(32, 28, 56, 52), Shape = RoofShape.Gable, Ridge = RidgeAxis.SouthNorth },
                },
            };
            var s = new LoadSection { WallDead = 10 };
            var r = GravityLoadPath.Run(b, s);
            var fw = FreeBody.Of(b, s, r, wing.Id);
            Assert.AreEqual(8, fw.Top, 1e-9);
            var weight = fw.Forces.Single(f => f.Part == FreeBodyPart.Weight);
            Assert.AreEqual(80, weight.Load.Dead, 1e-9);
            StringAssert.Contains(weight.What, "× 8 ft");
            var fs = FreeBody.Of(b, s, r, south.Id);
            Assert.AreEqual(9, fs.Top, 1e-9);
            Assert.AreEqual(90, fs.Forces.Single(f => f.Part == FreeBodyPart.Weight).Load.Dead, 1e-9);
        }
    }
}
