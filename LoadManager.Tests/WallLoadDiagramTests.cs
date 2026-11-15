using System.Linq;
using LoadManager.Wpf;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LoadManager.Tests
{
    /// <summary>The wall's load along it as stacked bands (owner 2026-11-14, UI audit D2): D at the bottom, zeros left out.</summary>
    [TestClass]
    public class WallLoadDiagramTests
    {
        [TestMethod]
        public void Bands_StackDThenLThenLrThenS_ZerosLeftOut()
        {
            var runs = new[]
            {
                new ProfileStep { A = 0, B = 4, Load = new LineLoad { Dead = 300, Live = 400 } },
                new ProfileStep { A = 4, B = 10, Load = new LineLoad { Dead = 150, RoofLive = 100, Snow = 0 } },
            };
            var bands = WallLoadDiagram.Bands(runs);
            Assert.AreEqual(4, bands.Count, "D and L on the first, D and Lr on the second: no zero blocks");
            var first = bands.Where(b => b.A == 0).OrderBy(b => b.Bottom).ToList();
            Assert.AreEqual(0, first[0].Kind); Assert.AreEqual(0, first[0].Bottom); Assert.AreEqual(300, first[0].TopPlf);
            Assert.AreEqual(1, first[1].Kind); Assert.AreEqual(300, first[1].Bottom); Assert.AreEqual(700, first[1].TopPlf);
            Assert.AreEqual(2, bands.Single(b => b.A == 4 && b.Kind == 2).Kind);
            Assert.AreEqual(700, WallLoadDiagram.MostOf(runs), 1e-9);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, WallLoadDiagram.KindsShown(runs).ToArray(), "S is zero everywhere: not in the key");
        }
    }
}
