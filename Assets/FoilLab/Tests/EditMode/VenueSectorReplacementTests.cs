using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    public class VenueSectorReplacementTests
    {
        GameObject root, wallA, wallB;
        Material mat;
        Mesh mesh;
        Texture2D tex;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("sector_root");
            wallA = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallB = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallA.transform.SetParent(root.transform); wallB.transform.SetParent(root.transform);
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
            mat = new Material(sh);
            var m = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, uv = new[] { Vector2.zero, Vector2.right, Vector2.up }, triangles = new[] { 0, 1, 2 } };
            mesh = m;
            tex = new Texture2D(4, 4);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(mat);
            Object.DestroyImmediate(mesh);
            Object.DestroyImmediate(tex);
        }

        static SectorManifest Manifest() => new SectorManifest
        {
            venue = "san-diego", sector = "hyatt", state = "synthetic_fixture", range_m = new[] { 0f, 400f },
            surface_ids = new[] { "bldg_a", "bldg_b" }, fallback = "A", rights_status = "owned_synthetic",
        };

        VenueSectorReplacement Build(bool optIn = true)
        {
            var r = root.AddComponent<VenueSectorReplacement>();
            r.optIn = optIn; r.mode = SectorMode.C_Hybrid; r.sharedMaterial = mat;
            r.Configure(Manifest());
            r.RegisterOriginals("bldg_a", wallA.GetComponent<Renderer>());
            r.RegisterOriginals("bldg_b", wallB.GetComponent<Renderer>());
            return r;
        }

        [Test]
        public void ManifestRoundTripsAndValidates()
        {
            var back = SectorManifest.FromJson(Manifest().ToJson());
            Assert.IsTrue(back.Validate(out var err), err);
            Assert.AreEqual(2, back.surface_ids.Length);
            var bad = Manifest(); bad.surface_ids = new[] { "x", "x" };
            Assert.IsFalse(bad.Validate(out _));
        }

        [Test]
        public void MissingCellLeavesOriginalsEnabled()
        {
            var r = Build();
            r.Apply();
            Assert.IsTrue(wallA.GetComponent<Renderer>().enabled);
            Assert.IsTrue(wallB.GetComponent<Renderer>().enabled);
            Assert.AreEqual(SurfaceStatus.MissingCell, r.StatusOf("bldg_a"));
        }

        [Test]
        public void InvalidCellLeavesOriginalsEnabled()
        {
            var r = Build();
            r.SetCell("bldg_a", new ReplacementCell { meshC = mesh, textureC = null });
            r.Apply();
            Assert.IsTrue(wallA.GetComponent<Renderer>().enabled);
            Assert.AreEqual(SurfaceStatus.InvalidCell, r.StatusOf("bldg_a"));
        }

        [Test]
        public void DisabledByDefaultDoesNothing()
        {
            var r = Build(optIn: false);
            r.SetCell("bldg_a", new ReplacementCell { meshC = mesh, textureC = tex });
            r.Apply();
            Assert.IsTrue(wallA.GetComponent<Renderer>().enabled);
        }

        [Test]
        public void ValidCellSwapsOnlyThatSurfaceWithSharedMaterial()
        {
            var r = Build();
            r.SetCell("bldg_a", new ReplacementCell { meshC = mesh, textureC = tex });
            r.Apply();
            Assert.IsFalse(wallA.GetComponent<Renderer>().enabled);
            Assert.IsTrue(wallB.GetComponent<Renderer>().enabled);
            Assert.AreEqual(SurfaceStatus.Replaced, r.StatusOf("bldg_a"));
            var swap = root.transform.Find("sector_bldg_a").GetComponent<MeshRenderer>();
            Assert.AreSame(mat, swap.sharedMaterial);

            r.mode = SectorMode.A_Existing; r.Apply();
            Assert.IsTrue(wallA.GetComponent<Renderer>().enabled);
            Assert.IsNull(root.transform.Find("sector_bldg_a"));
        }

        [Test]
        public void DestroyRestoresOriginalsAndReleasesOwnedAssets()
        {
            var r = Build();
            var ownedMesh = new Mesh { vertices = mesh.vertices, uv = mesh.uv, triangles = mesh.triangles };
            var ownedTex = new Texture2D(4, 4);
            r.SetCell("bldg_a", new ReplacementCell { meshC = ownedMesh, textureC = ownedTex, owned = true });
            r.Apply();
            Assert.IsFalse(wallA.GetComponent<Renderer>().enabled);

            Object.DestroyImmediate(r);
            Assert.IsTrue(wallA.GetComponent<Renderer>().enabled);
            Assert.IsNull(root.transform.Find("sector_bldg_a"));
            Assert.IsTrue(ownedMesh == null && ownedTex == null, "owned assets released");
            Assert.IsTrue(mat != null, "unowned shared material untouched");
        }

        [Test]
        public void ValidateRejectsUnreleasableManifests()
        {
            foreach (var rights in new[] { "pending", "restricted", null, "bogus" })
            {
                var m = Manifest(); m.rights_status = rights;
                Assert.IsFalse(m.Validate(out _), "rights " + rights);
            }
            var cleared = Manifest(); cleared.rights_status = "cleared";
            Assert.IsTrue(cleared.Validate(out var err), err);
            foreach (var state in new[] { "awaiting_capture", "curated", "solved", "registered", "trained", "nonsense" })
            {
                var m = Manifest(); m.state = state;
                Assert.IsFalse(m.Validate(out _), "state " + state);
            }
            var scaled = Manifest(); scaled.frame.venue_scale_applied = true;
            Assert.IsFalse(scaled.Validate(out _), "venue_scale_applied must be false");
            var unit = Manifest(); unit.frame.local = "feet";
            Assert.IsFalse(unit.Validate(out _));
        }

        [Test]
        public void RestoreLeavesRenderersItDidNotDisableAlone()
        {
            var rendA = wallA.GetComponent<Renderer>();
            rendA.enabled = false; // disabled by someone else before Apply
            var r = Build();
            r.SetCell("bldg_a", new ReplacementCell { meshC = mesh, textureC = tex });
            r.Apply();
            r.Restore();
            Assert.IsFalse(rendA.enabled, "renderer disabled by another system must stay disabled");
        }

        [Test]
        public void OnEnableRestoresHiddenRenderersAfterDomainReload()
        {
            var r = Build();
            r.SetCell("bldg_a", new ReplacementCell { meshC = mesh, textureC = tex });
            r.Apply();
            var rendA = wallA.GetComponent<Renderer>();
            Assert.IsFalse(rendA.enabled);

            // Simulate a domain reload: non-serialized bookkeeping is lost, serialized list survives.
            var t = typeof(VenueSectorReplacement);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            ((System.Collections.IList)t.GetField("hidden", flags).GetValue(r)).Clear();
            ((System.Collections.IDictionary)t.GetField("live", flags).GetValue(r)).Clear();
            t.GetMethod("OnEnable", flags).Invoke(r, null);

            Assert.IsTrue(rendA.enabled, "original re-enabled from serialized bookkeeping");
            Assert.IsNull(root.transform.Find("sector_bldg_a"), "stale replacement object removed");
        }
    }
}
