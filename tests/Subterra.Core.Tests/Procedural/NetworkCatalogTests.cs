using System.Collections.Generic;
using System.Linq;
using Subterra.Core.Geo;
using Subterra.Core.Model;
using Subterra.Core.Procedural;
using Subterra.Core.Tubes;
using Xunit;
using static Subterra.Core.Tests.Sites;

namespace Subterra.Core.Tests.Procedural
{
    public class NetworkCatalogTests
    {
        private static readonly FlatSampler Flat = new FlatSampler(R);

        private static TubeNetwork Net(string name, double lon0)
        {
            var site = Line(name, 0, lon0, 1000, 3, tweak: (i, n) => { n.Depth = 30; n.Height = 40; return n; });
            return NetworkCompiler.Compile(site, "Mun", R, Flat, new List<string>());
        }

        private static BodySpec Spec(bool withField) =>
            new BodySpec { Body = "Mun", Fields = withField ? new List<FieldSpec> { new FieldSpec { Name = "F", Biomes = { "Lowlands" } } } : new List<FieldSpec>() };

        [Fact]
        public void FindContainingNamed()
        {
            var catalog = new NetworkCatalog(Spec(true), R);
            var net = Net("A", 10);
            catalog.AddNamed(net);
            Assert.Same(net, catalog.FindContaining(BodyFrame.Direction(0, 10 + Deg(500)) * (R - 70 + 5)));
            Assert.Null(catalog.FindContaining(BodyFrame.Direction(0, 10 + Deg(500)) * (R + 1)));
        }

        [Fact]
        public void MissingCellsShrinkAfterAddCell()
        {
            var catalog = new NetworkCatalog(Spec(true), R);
            var pos = BodyFrame.Direction(0, 10) * R;
            var missing = catalog.MissingCellsNear(pos, 1000).ToList();
            Assert.NotEmpty(missing);
            catalog.AddCell(missing[0], new List<TubeNetwork>());
            Assert.DoesNotContain(missing[0], catalog.MissingCellsNear(pos, 1000));
            Assert.True(catalog.IsCellReady(missing[0]));
        }

        [Fact]
        public void NetworksNearUsesDistance()
        {
            var catalog = new NetworkCatalog(Spec(true), R);
            var near = Net("Near", 10);
            var far = Net("Far", 40);
            catalog.AddCell(catalog.Grid.CellOf(BodyFrame.Direction(0, 10)), new List<TubeNetwork> { near });
            catalog.AddCell(catalog.Grid.CellOf(BodyFrame.Direction(0, 40)), new List<TubeNetwork> { far });
            var found = catalog.NetworksNear(BodyFrame.Direction(0, 10 - Deg(2000)) * R, 4000).ToList();
            Assert.Contains(near, found);
            Assert.DoesNotContain(far, found);
        }

        [Fact]
        public void ReplaceSwapsNamedCellAndDugNetworks()
        {
            var catalog = new NetworkCatalog(Spec(true), R);
            TubeNetwork named = Net("Named", 10), inCell = Net("InCell", 40), dug = Net("Dug", 70);
            catalog.AddNamed(named);
            catalog.AddCell(catalog.Grid.CellOf(BodyFrame.Direction(0, 40)), new List<TubeNetwork> { inCell });
            catalog.PutDug(dug);
            Assert.Equal(3, catalog.All.Count());

            foreach (TubeNetwork old in new[] { named, inCell, dug })
            {
                TubeNetwork grown = old.WithPrimitives(new List<Subterra.Core.Sdf.Primitive>(), new Subterra.Core.Numerics.Vec3d[0], new double[0]);
                Assert.True(catalog.Replace(grown));
                Assert.Same(grown, catalog.Find(old.Id));
            }

            Assert.Equal(3, catalog.All.Count());
            Assert.False(catalog.Replace(Net("Unknown", 100)));
        }

        [Fact]
        public void DugTunnelsCanJoinAndLeave()
        {
            var catalog = new NetworkCatalog(Spec(true), R);
            TubeNetwork dug = Net("Dug", 70);
            catalog.PutDug(dug);
            catalog.PutDug(dug);
            Assert.Single(catalog.All);
            Assert.True(catalog.RemoveDug(dug.Id));
            Assert.Empty(catalog.All);
            Assert.False(catalog.RemoveDug(dug.Id));
        }

        [Fact]
        public void VersionRisesWithEveryChangeOfTheNetworks()
        {
            var catalog = new NetworkCatalog(Spec(true), R);
            int v = catalog.Version;
            TubeNetwork named = Net("Named", 10), inCell = Net("InCell", 40), dug = Net("Dug", 70);

            void Changed(string what)
            {
                Assert.True(catalog.Version > v, what + " must raise Version");
                v = catalog.Version;
            }

            catalog.AddNamed(named);
            Changed("AddNamed");
            catalog.AddCell(catalog.Grid.CellOf(BodyFrame.Direction(0, 40)), new List<TubeNetwork> { inCell });
            Changed("AddCell");
            catalog.PutDug(dug);
            Changed("PutDug");
            Assert.True(catalog.Replace(named.WithPrimitives(new List<Subterra.Core.Sdf.Primitive>(), new Subterra.Core.Numerics.Vec3d[0], new double[0])));
            Changed("Replace");
            Assert.True(catalog.RemoveDug(dug.Id));
            Changed("RemoveDug");

            // Reading, or a change that did nothing, leaves it alone.
            Assert.False(catalog.RemoveDug(dug.Id));
            Assert.False(catalog.Replace(Net("Unknown", 100)));
            Assert.Equal(v, catalog.Version);
        }

        // The catalog may skip its networks at once (a craft in orbit) or walk them any way it likes: it must answer as
        // asking every network one by one does.
        [Fact]
        public void QueriesAnswerAsAskingEveryNetwork()
        {
            var catalog = new NetworkCatalog(Spec(true), R);
            catalog.AddNamed(Net("Named", 10));
            catalog.AddCell(catalog.Grid.CellOf(BodyFrame.Direction(0, 40)), new List<TubeNetwork> { Net("CellA", 40), Net("CellB", 40 + Deg(3000)) });
            catalog.PutDug(Net("Dug", 70));
            Assert.Equal(new[] { "Named", "CellA", "CellB", "Dug" }, catalog.All.Select(n => n.SiteName));

            int inside = 0, near = 0, around = 0;
            foreach (double lon in new[] { 10, 10 + Deg(500), 40, 40 + Deg(1000), 40 + Deg(3500), 70 + Deg(200), 130 })
            {
                foreach (double height in new[] { -60000.0, -500, -90, -70, -60, -40, -25, -5, 0, 5, 14, 16, 200, 3000, 60000, 1e7 })
                {
                    Subterra.Core.Numerics.Vec3d p = BodyFrame.Direction(0, lon) * (R + height);
                    TubeNetwork containing = catalog.All.FirstOrDefault(n => n.Bounds.Contains(n.ToLocal(p)) && n.IsInside(n.ToLocal(p)));
                    Assert.Same(containing, catalog.FindContaining(p));
                    inside += containing != null ? 1 : 0;

                    foreach (float margin in new[] { 0.5f, 15f, 60f })
                    {
                        TubeNetwork close = catalog.All.FirstOrDefault(n => n.Bounds.DistanceTo(n.ToLocal(p)) < margin && n.Sdf.Distance(n.ToLocal(p)) < margin);
                        Assert.Same(close, catalog.FindNear(p, margin));
                        near += close != null ? 1 : 0;
                    }

                    foreach (double radius in new[] { 1.0, 300, 4000, 70000 })
                    {
                        List<TubeNetwork> wanted = catalog.All.Where(n => n.Bounds.DistanceTo(n.ToLocal(p)) <= radius).ToList();
                        Assert.Equal(wanted, catalog.NetworksNear(p, radius).ToList());
                        around += wanted.Count;
                    }
                }
            }

            Assert.True(inside > 5 && near > inside && around > 50, $"{inside} inside, {near} near, {around} around: the points test nothing");
        }

        [Fact]
        public void EmptyCatalogFindsNothing()
        {
            var catalog = new NetworkCatalog(Spec(false), R);
            Subterra.Core.Numerics.Vec3d p = BodyFrame.Direction(0, 10) * R;
            Assert.Null(catalog.FindContaining(p));
            Assert.Null(catalog.FindNear(p, 100));
            Assert.Empty(catalog.NetworksNear(p, 1e9));
        }

        [Fact]
        public void NoFieldsNoMissingCells() =>
            Assert.Empty(new NetworkCatalog(Spec(false), R).MissingCellsNear(BodyFrame.Direction(0, 10) * R, 60000));
    }
}
