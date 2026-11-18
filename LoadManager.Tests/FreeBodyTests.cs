using System.Linq;
using BuildingModel.Geometry;
using BuildingModel.Model;
using LoadManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LoadManager.Tests
{
    /// <summary>The free body of a whole wall, beam and column (WISE) against hand calculations: each one balances.</summary>
    [TestClass]
    public class FreeBodyTests
    {
        private const double Tol = 1e-6;
        /// <summary>The floor deck (ft): a wall stops at the deck's underside of the level over it (BuildingModel docs/HEIGHTS-RULES.md H1, 2026-11-17).</summary>
        private const double Deck = 0.75 / 12;

        /// <summary>
        /// A wall from the ground to the roof (19 ft), 30 ft long, Level 2 at 10 ft. Level 2 D 12 psf over 6 ft: 72 plf;
        /// roof D 15 over 10 ft: 150 plf; walls 10 psf. Free body of the whole wall: E 72 × 30 = 2160 at 10 ft, and the
        /// roof (a member, owner 2026-11-11: I, Other the roof) 150 × 30 = 4500 at 19 ft; W 10 × 19 × 30 = 5700; S under it 412 plf (72 + 150 + 9 × 10 above Level 2, 10 × 10 below)
        /// × 30 = 12,360 = 2160 + 4500 + 5700. Nothing between its own two stories: they are inside it. The joists' and rafters'
        /// own weight is added to each level's D (D2 = 12 + F2, Dr = 15 + Fr; owner 2026-11-12).
        /// </summary>
        [TestMethod]
        public void WholeWall_TwoStories_FloorRoofWeightAndTheFoundation()
        {
            var b = Building.New("Two");
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 19);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var s = b.AddWall(b.Ground, rf, 0, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 12, 30, 12);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 12 });
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 15 });
            LoadSection.SetWallDead(b, 10);
            double D2 = 12 + FramingWeight.PsfOn(b, l2), Dr = 15 + FramingWeight.PsfOn(b, rf);

            var fb = FreeBody.Of(b, LoadSection.Read(b), null, s.Id);
            Assert.AreEqual("wall", fb.Kind);
            var ext = fb.Of(FreeBodyPart.External).ToList();
            Assert.AreEqual(1, ext.Count, "the floor; the roof is a member (owner 2026-11-11)");
            Assert.AreEqual(6 * D2, ext.Single(f => f.Z == 10).Load.Dead, Tol);
            var roof = fb.Of(FreeBodyPart.Internal).ToList();
            Assert.IsTrue(roof.Count > 0 && roof.All(f => f.Other == FreeBody.RoofMember(b) && !f.Up && System.Math.Abs(f.Z - 19) < Tol),
                "the roof bears on it, at its rafters: pairs with the roof's free body");
            Assert.AreEqual(10 * Dr * 30, fb.Total(FreeBodyPart.Internal, null), Tol, "150 plf × 30 ft, and the rafters");
            Assert.AreEqual(10 * 30 * (19 - Deck), fb.Total(FreeBodyPart.Weight, null), Tol, "to the roof deck's underside");
            var sup = fb.Of(FreeBodyPart.Support).Single();
            Assert.AreEqual(0, sup.Z, Tol);
            Assert.AreEqual(6 * D2 + 10 * Dr + 10 * (19 - Deck), sup.Load.Dead, Tol);
            Assert.IsTrue(sup.Up);
            Assert.AreEqual((6 * D2 + 10 * Dr) * 30 + 10 * 30 * (19 - Deck), fb.Total(FreeBodyPart.Support, null), Tol);
            Assert.AreEqual(0, fb.Imbalance(null), Tol);
            var c = fb.Combinations(DesignMethod.Asd);
            Assert.IsTrue(c.Count > 0);
            Assert.IsTrue(c.All(x => System.Math.Abs(fb.Imbalance(x)) < Tol));
        }

        /// <summary>
        /// The beam of GravityLoadPathTests.WallOnABeam_TwoStories: E the floor D 100, L 400 plf over 30 ft and the wall on it
        /// D 200, Lr 200 plf from 10 to 20 ft; S 2500 D, 6000 L, 1000 Lr at each end. In D + L: E 3000 + 12,000 + 2000 = 17,000,
        /// S 2 × (2500 + 6000) = 17,000. The column under its start: E 2500 D from the beam at Level 2, S the same at its base.
        /// The joists' and rafters' own weight is added to each level's D (D2 = 10 + F2, Dr = 10 + Fr; owner 2026-11-12).
        /// </summary>
        [TestMethod]
        public void BeamAndColumn_Balance()
        {
            var b = Building.New("Two");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 20);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddWall(l2, rf, 0, 0, 30, 0);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            b.AddWall(l2, rf, 10, 10, 20, 10);
            var bm = b.AddBeam(l2, 0, 10, 30, 10);
            var c1 = b.AddColumn(b.Ground, l2, 0, 10);
            b.AddColumn(b.Ground, l2, 30, 10);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 10, RoofLive = 20 });
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10, Live = 40 });
            LoadSection.SetWallDead(b, 10);
            var s = LoadSection.Read(b);
            double D2 = 10 + FramingWeight.PsfOn(b, l2), Dr = 10 + FramingWeight.PsfOn(b, rf);
            double inDL = 30 * 10 * D2 + 12000 + (10 * Dr + 10 * (10 - Deck)) * 10;   // the floor's D, its L, the wall's D over 10 ft (to the roof deck's underside)
            double end = 15 * 10 * D2 + (10 * Dr + 10 * (10 - Deck)) * 10 / 2;         // D at each end

            var fb = FreeBody.Of(b, s, null, bm.Id);
            Assert.AreEqual("beam", fb.Kind);
            var dl = LoadCombinations.Asd().First(x => x.Name == "D + L");
            // E the floor; I the wall standing on it (its reaction where the beam is cut from it) and the columns under its ends
            Assert.AreEqual(inDL, fb.Forces.Where(f => !f.Up).Sum(f => f.Resultant(dl)), Tol);
            Assert.IsTrue(fb.Of(FreeBodyPart.External).Any() && fb.Of(FreeBodyPart.Internal).Any(f => !f.Up && f.Other != null), "the floor E, the wall on it I");
            Assert.AreEqual(inDL, fb.HeldUp(dl), Tol);
            Assert.AreEqual(0, fb.Imbalance(dl), Tol);
            Assert.AreEqual(2, fb.Of(FreeBodyPart.Internal).Count(f => f.Up), "its ends on the columns: I, the columns' reactions");
            Assert.IsFalse(fb.Of(FreeBodyPart.Support).Any(), "nothing of the foundation's on a beam");
            Assert.AreEqual(0, fb.Total(FreeBodyPart.Weight, dl), Tol);

            var fc = FreeBody.Of(b, s, null, c1.Id);
            Assert.AreEqual(end, fc.Of(FreeBodyPart.Internal).Single().Load.Dead, Tol, "the beam's end on it: I");
            Assert.AreEqual(bm.Id, fc.Of(FreeBodyPart.Internal).Single().Other);
            Assert.AreEqual(10, fc.Of(FreeBodyPart.Internal).Single().Z, Tol);
            Assert.AreEqual(end, fc.Of(FreeBodyPart.Support).Single().Load.Dead, Tol, "the foundation under it: S");
            Assert.IsTrue(fc.Combinations(DesignMethod.Asd).All(x => System.Math.Abs(fc.Imbalance(x)) < Tol));

            // the beam and the column together: the beam's start on the column is a pair inside the body, both halves cancel
            var both = FreeBody.OfBody(b, s, null, new[] { bm.Id, c1.Id });
            Assert.AreEqual("body", both.Kind);
            Assert.AreEqual(2, both.InsideForces.Count(), "the beam's start reaction and its load on the column");
            Assert.AreEqual(0, both.Imbalance(dl), Tol);
            Assert.AreEqual(inDL, both.HeldUp(dl), Tol, "held up by the foundation under the column and the other column");
            Assert.AreEqual(1, both.Of(FreeBodyPart.Support).Count());
            Assert.AreEqual(1, both.Of(FreeBodyPart.Internal).Count(f => f.Up), "the beam's end on the other column: the cut");
        }

        /// <summary>
        /// A beam with several loads on it, none of them uniform (owner: every load on a beam on its own, never the largest):
        /// the floor's share with a heavier zone over part of it, and the wall standing on it with a heavier roof zone over part
        /// of the wall. Its reactions are the statics of each load on its own: ΣFz = 0 and ΣM = 0 about its start in every
        /// combination; the wall's base onto it and its load from the wall are equal and opposite, place by place; the wall
        /// alone, the beam alone and the two together balance.
        /// </summary>
        [TestMethod]
        public void ABeamsLoads_EachOnItsOwn_NeverTheLargest()
        {
            var b = Building.New("Two");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 20);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            b.AddWall(l2, rf, 0, 0, 30, 0);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            var wall = b.AddWall(l2, rf, 10, 10, 20, 10);
            var bm = b.AddBeam(l2, 0, 10, 30, 10);
            b.AddColumn(b.Ground, l2, 0, 10);
            b.AddColumn(b.Ground, l2, 30, 10);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 10, RoofLive = 20 });
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10, Live = 40 });
            LoadSection.SetWallDead(b, 10);
            LoadSection.SetZones(b, new[]
            {
                new LoadZone { LevelId = rf.Id, Name = "Mech", X0 = 10, Y0 = 0, X1 = 14, Y1 = 20, Load = new AreaLoad { Dead = 40 } },
                new LoadZone { LevelId = l2.Id, Name = "Files", X0 = 20, Y0 = 0, X1 = 26, Y1 = 20, Load = new AreaLoad { Dead = 30, Live = 100 } },
            });
            var s = LoadSection.Read(b);
            var path = GravityLoadPath.Run(b, s);
            var r = path.Beams[bm.Id];
            Assert.IsTrue(r.FromLevelProfile.Steps.Select(x => x.Load.Dead).Distinct().Count() > 1, "the floor's share varies along the beam");
            Assert.IsTrue(r.Partials.Where(p => p.From == wall.Id).Select(p => p.Load.Dead).Distinct().Count() > 1, "the wall's load varies along it");

            var fb = FreeBody.Of(b, s, path, bm.Id);
            var wf = FreeBody.Of(b, s, path, wall.Id);
            var both = FreeBody.OfBody(b, s, path, new[] { bm.Id, wall.Id });
            foreach (var c in LoadCombinations.Asd().Where(x => x.Types.All(t => t == LoadType.Dead || t == LoadType.Live || t == LoadType.RoofLive)))
            {
                Assert.AreEqual(0, fb.Imbalance(c), Tol, $"{c.Name}: the beam, ΣFz");
                // ΣM about its start: each load at its own place, the end's reaction at L
                double m = fb.Forces.Where(f => !f.Up).Sum(f => f.Resultant(c) * (f.A + f.B) / 2);
                double rEnd = fb.Forces.Single(f => f.Up && f.A > 1).Resultant(c);
                Assert.AreEqual(m, rEnd * r.Span, 1.0, $"{c.Name}: the beam, ΣM about its start");
                Assert.AreEqual(0, wf.Imbalance(c), Tol, $"{c.Name}: the wall");
                Assert.AreEqual(0, both.Imbalance(c), Tol, $"{c.Name}: the two together");
                // the pair between them: the wall's base on the beam and the beam's load from it, equal and opposite
                double onBeam = fb.Forces.Where(f => f.Other == wall.Id).Sum(f => f.Resultant(c));
                double underWall = wf.Forces.Where(f => f.Other == bm.Id && f.Up).Sum(f => f.Resultant(c));
                Assert.AreEqual(onBeam, underWall, Tol, $"{c.Name}: the pair");
                double moOn = fb.Forces.Where(f => f.Other == wall.Id).Sum(f => f.Resultant(c) * (f.A + f.B) / 2);
                if (c.Name == "D")
                {
                    // by hand: the roof zone replaces the roof's dead over x 10 to 14, a 10 ft strip, and the wall's own 10 psf x 10 ft:
                    // 4 ft at 400 + 100 = 500 plf, 6 ft at 100 + 100 = 200 plf: 2000 + 1200 = 3200 lb, its centroid
                    // (2000 x 12 + 1200 x 17) / 3200 = 13.875 ft (the largest over the wall, 500 plf x 10 ft at 15 ft, was 5000 lb);
                    // the rafters' own weight Fr (psf) is added to the zone's and the roof's D alike (owner 2026-11-12)
                    double fr = 10 * FramingWeight.PsfOn(b, rf);
                    double w = 10 * (10 - Deck);   // the wall's own, to the roof deck's underside (HEIGHTS-RULES H1)
                    double a4 = 4 * (400 + w + fr), a6 = 6 * (100 + w + fr);
                    Assert.AreEqual(a4 + a6, onBeam, Tol, "D: the wall on the beam");
                    Assert.AreEqual((a4 * 12 + a6 * 17) / (a4 + a6), moOn / onBeam, 1e-6, "D: where it sits");
                }
            }

            // every member and the whole structure, ΣFz and ΣM in every gravity combination
            var g = GravityBalance.Run(b, s, path);
            Assert.AreEqual(0, g.Problems.Count, string.Join("\n", g.Problems.Select(p => p.Message)));
            Assert.AreEqual(g.Bodies.Count, g.Balanced.Count);
            Assert.AreEqual(b.Walls.Count + b.Beams.Count + b.Columns.Count + 1, g.Bodies.Count, "every member and the roof");
            Assert.IsNull(g.WholeOutOfBalance);

            // a load put in the wrong place along its member: ΣFz still right, ΣM shows it
            var d = LoadCombinations.Asd().First(x => x.Name == "D");
            var moved = FreeBody.Of(b, s, path, bm.Id);
            Assert.IsNull(moved.OutOfBalance(d));
            var p0 = moved.Forces.First(f => f.Other == wall.Id);
            p0.A += 3; p0.B += 3;
            Assert.AreEqual(0, moved.Imbalance(d), Tol, "ΣFz does not see it");
            StringAssert.StartsWith(moved.OutOfBalance(d) ?? "", "ΣM", "ΣM does");
        }

        /// <summary>
        /// The roof's share at each rafter (owner 2026-11-11): a flat roof 30 × 20 ft framed S-N, rafters at 24": at x = 0, 2,
        /// …, 30 on the S and N walls. D 15 psf. A rafter inside the wall takes 2 ft of its line: the S wall's line × 2. The points
        /// add up to the line, kind by kind, gravity and the wind (−30 psf); the W and E walls, along the rafters, keep a line.
        /// The roof, each wall and the whole balance (ΣFz, ΣM) in every combination.
        /// </summary>
        [TestMethod]
        public void TheRoof_APointAtEachRafter_AddingUpToTheLine()
        {
            var b = Building.New("One");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            b.Defaults.RafterSpacing = 24;
            var rf = b.AddLevel("Roof", 10);
            var d = b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            FramingAreas.Place(b, d, new Rect2(0, 0, 30, 20), SpanDirection.SouthNorth);
            var sw = b.AddWall(b.Ground, rf, 0, 0, 30, 0);
            b.AddWall(b.Ground, rf, 0, 20, 30, 20);
            var ww = b.AddWall(b.Ground, rf, 0, 0, 0, 20);
            b.AddWall(b.Ground, rf, 30, 0, 30, 20);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 15, RoofLive = 20 });
            LoadSection.SetWallDead(b, 10);
            var s = LoadSection.Read(b);
            var path = GravityLoadPath.Run(b, s);
            string roof = FreeBody.RoofMember(b);
            var line = path[GravityLoadPath.Key(sw.Id, rf.Id)].FromLevelProfile;

            var wall = FreeBody.Of(b, s, path, sw.Id);
            var points = wall.Of(FreeBodyPart.Internal).Where(f => f.Other == roof && !f.IsLine).ToList();
            Assert.AreEqual(16, points.Count, "a rafter every 2 ft from 2 to 28, the deck's edge on the W and E walls at 0 and 30 (no rafter on a wall: owner 2026-11-16)");
            CollectionAssert.AreEqual(Enumerable.Range(0, 16).Select(k => 2.0 * k).ToList(), points.Select(f => System.Math.Round(f.A, 6)).ToList());
            var mid = points.Single(f => System.Math.Abs(f.A - 14) < 1e-6);
            Assert.AreEqual(2 * line.At(14).Dead, mid.Load.Dead, Tol, "2 ft of the line");
            Assert.AreEqual(line.Total().Dead, wall.Of(FreeBodyPart.Internal).Where(f => f.Other == roof).Sum(f => f.Load.Dead * (f.IsLine ? f.B - f.A : 1)), Tol, "the points add up to the line");
            Assert.AreEqual(line.Total().RoofLive, wall.Of(FreeBodyPart.Internal).Where(f => f.Other == roof).Sum(f => f.Load.RoofLive * (f.IsLine ? f.B - f.A : 1)), Tol);
            Assert.IsTrue(wall.Combinations(DesignMethod.Asd).All(x => wall.OutOfBalance(x) == null), "the wall, ΣM too: the points where the line's moment is");

            var side = FreeBody.Of(b, s, path, ww.Id);
            Assert.IsTrue(side.Of(FreeBodyPart.Internal).Where(f => f.Other == roof).All(f => f.IsLine), "along the rafters: a line");

            var rb = FreeBody.Of(b, s, path, roof);
            Assert.AreEqual(16, rb.Of(FreeBodyPart.Internal).Count(f => f.Other == sw.Id && !f.IsLine), "the roof's halves, at the same rafters");
            Assert.IsTrue(rb.Combinations(DesignMethod.Asd).All(x => rb.OutOfBalance(x) == null), "the roof");

            var up = WindUplift.Run(b, s, new[] { new RoofWindCase { Name = "uniform", PressureAt = (x, y) => -30 } }, null);
            var wind = FreeBody.OfBody(b, s, path, new[] { sw.Id }, null, up, "uniform");
            var ties = wind.Of(FreeBodyPart.Internal).Where(f => f.Other == roof && f.IsWind).ToList();
            Assert.AreEqual(16, ties.Count(f => !f.IsLine), "a tie at each rafter");
            var run = up.Runs.Single(r => r.Case.Name == "uniform");
            double tieLine = run.Path[GravityLoadPath.Key(sw.Id, rf.Id)].FromLevelProfile.Total().Wind;
            Assert.AreEqual(tieLine, ties.Sum(f => f.Load.Winds["uniform"] * (f.IsLine ? f.B - f.A : 1)), Tol, "the ties add up to the line, in the case");
            Assert.IsTrue(wind.Combinations(DesignMethod.Asd).All(x => wind.OutOfBalance(x) == null), "the wall in the wind case");
            var all = FreeBody.OfBody(b, s, path, b.Walls.Select(w => w.Id).Concat(new[] { roof }), null, up, "uniform");
            Assert.IsFalse(all.Of(FreeBodyPart.Internal).Any(), "the whole: no cut");
            Assert.IsTrue(all.Combinations(DesignMethod.Asd).All(x => all.OutOfBalance(x) == null), "the whole");
        }

        /// <summary>
        /// The roof a member in a wind case (owner 2026-11-11: its gravity and its wind reach the walls as pairs): a flat roof
        /// 30 × 20 ft on four walls, lifted 30 psf. Its own wind E −30 × 600 = 18,000 lb up; the walls hold it down at the ties
        /// (I, down on the roof); each wall has the same tie pulling it up (I, Other the roof). Both balance in every combination,
        /// and so does the whole, the roof inside it.
        /// </summary>
        [TestMethod]
        public void TheRoof_AMember_ItsWindTiedToTheWalls()
        {
            var b = Building.New("One");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var rf = b.AddLevel("Roof", 10);
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var sw = b.AddWall(b.Ground, rf, 0, 0, 30, 0);
            b.AddWall(b.Ground, rf, 0, 20, 30, 20);
            b.AddWall(b.Ground, rf, 0, 0, 0, 20);
            b.AddWall(b.Ground, rf, 30, 0, 30, 20);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 15, RoofLive = 20 });
            LoadSection.SetWallDead(b, 10);
            var s = LoadSection.Read(b);
            var up = WindUplift.Run(b, s, new[] { new RoofWindCase { Name = "uniform", PressureAt = (x, y) => -30 } }, null);
            string roof = FreeBody.RoofMember(b);
            Assert.AreEqual(rf.Id, roof);

            var rb = FreeBody.OfBody(b, s, null, new[] { roof }, null, up, "uniform");
            double ownWind = rb.Of(FreeBodyPart.External).Where(f => f.IsWind)
                .Sum(f => (f.Up ? -1 : 1) * f.Load.Winds["uniform"] * (f.IsLine ? f.B - f.A : 1));
            Assert.AreEqual(18000, System.Math.Abs(ownWind), 1, "the roof's own wind, all of it");
            Assert.IsTrue(rb.Of(FreeBodyPart.Internal).Any(f => f.What.EndsWith("(the ties)")), "the ties to the walls");
            Assert.IsTrue(rb.Combinations(DesignMethod.Asd).All(x => rb.OutOfBalance(x) == null), "the roof: ΣFz and ΣM, every combination");

            var wall = FreeBody.OfBody(b, s, null, new[] { sw.Id }, null, up, "uniform");
            Assert.IsTrue(wall.Of(FreeBodyPart.Internal).Where(f => f.Load.Wind("uniform") != 0).All(f => f.Other == roof), "the wind reaches the wall from the roof");
            Assert.IsTrue(wall.Combinations(DesignMethod.Asd).All(x => wall.OutOfBalance(x) == null), "the wall, every combination");

            var all = FreeBody.OfBody(b, s, null, b.Walls.Select(w => w.Id).Concat(new[] { roof }), null, up, "uniform");
            Assert.IsFalse(all.Of(FreeBodyPart.Internal).Any(), "the whole: no cut");
            Assert.IsTrue(all.Combinations(DesignMethod.Asd).All(x => all.OutOfBalance(x) == null), "the whole, every combination");
        }

        /// <summary>
        /// The two-story box of <see cref="BeamAndColumn_Balance"/>: the wall on Level 2 over the ground's wall. Alone, the
        /// lower wall is cut from the upper (I, down onto it); alone, the upper is cut from the lower (I, up under it); both
        /// together, the pair is inside: E, W and the foundation's S only, in equilibrium. All selected: the whole structure.
        /// </summary>
        [TestMethod]
        public void StackedWalls_TheCutMovesWithTheSelection()
        {
            var b = Building.New("Two");
            b.Roof.Shape = RoofShape.Flat;
            b.Roof.Overhang = 0;
            var l2 = b.AddLevel("Level 2", 10);
            var rf = b.AddLevel("Roof", 20);
            b.AddDiaphragm(l2, new Rect2(0, 0, 30, 20));
            b.AddDiaphragm(rf, new Rect2(0, 0, 30, 20));
            var lo = b.AddWall(b.Ground, l2, 0, 0, 30, 0);
            b.AddWall(b.Ground, l2, 0, 20, 30, 20);
            var up = b.AddWall(l2, rf, 0, 0, 30, 0);
            b.AddWall(l2, rf, 0, 20, 30, 20);
            LoadSection.SetLevel(b, rf.Id, new AreaLoad { Dead = 10, RoofLive = 20 });
            LoadSection.SetLevel(b, l2.Id, new AreaLoad { Dead = 10, Live = 40 });
            LoadSection.SetWallDead(b, 10);
            var s = LoadSection.Read(b);
            var d = LoadCombinations.Asd().First(x => x.Name == "D");

            var lower = FreeBody.Of(b, s, null, lo.Id);
            var onIt = lower.Of(FreeBodyPart.Internal).Single();
            Assert.AreEqual(up.Id, onIt.Other);
            Assert.IsFalse(onIt.Up, "the upper wall bears down on it");
            Assert.AreEqual(0, lower.Imbalance(d), Tol);

            var upper = FreeBody.Of(b, s, null, up.Id);
            var under = upper.Of(FreeBodyPart.Internal).Single(f => f.Other != FreeBody.RoofMember(b));
            Assert.AreEqual(lo.Id, under.Other);
            Assert.IsTrue(under.Up, "the lower wall holds it up");
            Assert.IsFalse(upper.Of(FreeBodyPart.Support).Any(), "not on the foundation");
            Assert.AreEqual(onIt.Resultant(d), under.Resultant(d), Tol, "equal and opposite");

            var stack = FreeBody.OfBody(b, s, null, new[] { lo.Id, up.Id });
            Assert.AreEqual(2, stack.InsideForces.Count());
            Assert.IsTrue(stack.Of(FreeBodyPart.Internal).All(f => f.Other == FreeBody.RoofMember(b)), "cut from the roof only");
            Assert.AreEqual(0, stack.Imbalance(d), Tol);
            Assert.AreEqual(lower.Total(FreeBodyPart.Support, d), stack.Total(FreeBodyPart.Support, d), Tol, "the foundation holds the stack");

            var walls = FreeBody.OfBody(b, s, null, b.Walls.Select(w => w.Id));
            Assert.IsTrue(walls.Of(FreeBodyPart.Internal).All(f => f.Other == FreeBody.RoofMember(b)), "the walls alone: cut from the roof");
            Assert.AreEqual(0, walls.Imbalance(d), Tol);

            // the roof's own free body: its loads (E) on the walls under it (I, up): 10 psf × 30 × 20 = 6000 D, and the rafters' own weight
            var roofBody = FreeBody.Of(b, s, null, FreeBody.RoofMember(b));
            Assert.IsNotNull(roofBody);
            Assert.AreEqual(600 * (10 + FramingWeight.PsfOn(b, rf)), roofBody.Total(FreeBodyPart.External, d), Tol);
            Assert.IsTrue(roofBody.Of(FreeBodyPart.Internal).All(f => f.Up));
            Assert.IsTrue(roofBody.Combinations(DesignMethod.Asd).All(x => roofBody.OutOfBalance(x) == null), "ΣFz and ΣM, every combination");

            var all = FreeBody.OfBody(b, s, null, b.Walls.Select(w => w.Id).Concat(new[] { FreeBody.RoofMember(b) }));
            Assert.IsFalse(all.Of(FreeBodyPart.Internal).Any(), "the whole structure, roof and all: no cut");
            Assert.AreEqual(0, all.Imbalance(d), Tol);
        }
    }
}
