using System;
using Bvn.Core;
using UnityEditor;
using UnityEngine;

namespace Bvn.Editor
{
    public static class BvnMenuChecks
    {
        [MenuItem("BVN/Run Core Self-Tests")]
        public static void RunCoreSelfTests()
        {
            var failures = BvnSelfTests.RunAll();
            if (failures.Count == 0)
                UnityEngine.Debug.Log("[BVN] Core Self-Tests PASSED (all assertions passed).");
            else
                UnityEngine.Debug.LogError("[BVN] Core Self-Tests FAILED:\n" + string.Join("\n", failures));
        }

        [MenuItem("BVN/Validate Resources & Catalog")]
        public static void ValidateCatalog()
        {
            var catTa = Resources.Load<TextAsset>("BVN/Data/catalog");
            if (catTa == null)
            {
                UnityEngine.Debug.LogError("[BVN] Missing Resources/BVN/Data/catalog.json");
                return;
            }
            var cat = CatalogData.FromJson(catTa.text);
            int extF = 0, extA = 0, extM = 0;
            foreach (var f in cat.Fighters) if (f.Extracted) extF++;
            foreach (var a in cat.Assists) if (a.Extracted) extA++;
            foreach (var m in cat.Maps) if (m.Extracted) extM++;
            UnityEngine.Debug.Log($"[BVN] Catalog OK: fighters={cat.Fighters.Count} (ready variants={extF}), assists={cat.Assists.Count} (ready={extA}), maps={cat.Maps.Count} (ready={extM})");
        }

        public static void BatchVerify()
        {
            var failures = BvnSelfTests.RunAll();
            if (failures.Count > 0)
                throw new Exception("Core Self-Tests failed:\n" + string.Join("\n", failures));
            ValidateCatalog();
        }
    }
}
