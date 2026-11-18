using System.Linq;
using BuildingModel.Geometry;
using BuildingModel.Model;
using LoadManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LoadManager.Tests
{
    /// <summary>
    /// The framing's own weight by each diaphragm's system (BuildingModel HEIGHTS-RULES H7): trusses and I-joists by others weigh
    /// what their maker says (Model defaults TrussWeightPsf, IJoistWeightPsf); not entered, trusses are weighed by their lumber
    /// (H7a), I-joists by the sawn joists' standing in, and the load path says so.
    /// </summary>
    [TestClass]
    public class TrussWeightTests
    {
        /// <summary>A 20 x 20 box, Level 2 at 10 ft its floor (framed S-N), Level 3 at 19 ft over it; the floor's system as given.</summary>
        private static Building Box(FloorSystem system, out Level l2)
        {
            var b = Building.New();
            l2 = b.AddLevel("Level 2", 10);
            var l3 = b.AddLevel("Level 3", 19);
            var d = b.AddDiaphragm(l2, new Rect2(0, 0, 20, 20));
            FramingAreas.Place(b, d, new Rect2(0, 0, 20, 20), SpanDirection.SouthNorth);
            d.System = system;
            b.AddDiaphragm(l3, new Rect2(0, 0, 20, 20));
            foreach (var (lo, hi) in new[] { (b.Ground, l2), (l2, l3) })
            {
                b.AddWall(lo, hi, 0, 0, 20, 0); b.AddWall(lo, hi, 20, 0, 20, 20);
                b.AddWall(lo, hi, 20, 20, 0, 20); b.AddWall(lo, hi, 0, 20, 0, 0);
            }
            return b;
        }

        /// <summary>
        /// Sawn: the joists' weight over the spacing, as before. Trusses with no weight entered: weighed by their lumber (H7a), two
        /// 2x4 chords and 45° webs: DF-L 2x4 1.247 plf (34.2 pcf × 5.25 / 144), × (2 + √2) = 4.258 plf, over 2 ft = 2.129 psf; named in
        /// the load path's notes. With no truss lumber, the sawn joists' stand in, as for I-joists. Entered, 3.5 psf: 3.5, and no note. A sawn part of the level beside them (a second diaphragm
        /// framed S-N): the heavier of the two everywhere, so 3.5 when the trusses are heavier, the sawn when they are lighter (0.5).
        /// </summary>
        [TestMethod]
        public void TrussesWeighTheirMakersPsf_TheirLumberUntilEntered()
        {
            var sawnB = Box(FloorSystem.Sawn, out var s2);
            double sawn = FramingWeight.PsfOn(sawnB, s2);
            Assert.IsTrue(sawn > 0);
            Assert.AreEqual(sawn, FramingWeight.SawnPsfOn(sawnB, s2), 1e-12);

            var b = Box(FloorSystem.Trusses, out var l2);
            Assert.AreEqual("2x4", b.Defaults.TrussLumberSize);
            Assert.AreEqual(2.129, FramingWeight.PsfOn(b, l2), 1e-3, "two 2x4 chords and 45° webs at 24\"");
            Assert.AreEqual(0, FramingWeight.StandIns(b, l2).Count);
            Assert.IsTrue(FramingWeight.TrussesEstimated(b, l2));
            var r = GravityLoadPath.Run(b, LoadSection.Read(b));
            Assert.IsTrue(r.Notes.Any(n => n.Contains("Level 2: the trusses' own weight is not entered") && n.Contains("2.13 psf (H7a)")), string.Join("\n", r.Notes));
            b.Defaults.FloorTrussSpacing = 16;
            Assert.AreEqual(3.194, FramingWeight.PsfOn(b, l2), 1e-3, "at 16\"");
            b.Defaults.FloorTrussSpacing = 24;
            b.Defaults.TrussLumberSize = null;
            Assert.AreEqual(sawn, FramingWeight.PsfOn(b, l2), 1e-12, "no truss lumber: the sawn joists stand in");
            CollectionAssert.AreEqual(new[] { "trusses" }, FramingWeight.StandIns(b, l2));
            b.Defaults.TrussLumberSize = "2x4";

            b.Defaults.TrussWeightPsf = 3.5;
            Assert.AreEqual(3.5, FramingWeight.PsfOn(b, l2), 1e-12);
            Assert.AreEqual(0, FramingWeight.StandIns(b, l2).Count);
            Assert.IsFalse(FramingWeight.TrussesEstimated(b, l2));
            Assert.IsFalse(GravityLoadPath.Run(b, LoadSection.Read(b)).Notes.Any(n => n.Contains("own weight is not entered")));

            var side = b.AddDiaphragm(l2, new Rect2(20, 0, 30, 20));
            FramingAreas.Place(b, side, new Rect2(20, 0, 30, 20), SpanDirection.SouthNorth);
            Assert.AreEqual(System.Math.Max(3.5, sawn), FramingWeight.PsfOn(b, l2), 1e-12, "the heavier");
            b.Defaults.TrussWeightPsf = 0.5;
            Assert.AreEqual(System.Math.Max(0.5, sawn), FramingWeight.PsfOn(b, l2), 1e-12, "the heavier");
        }
    }
}
