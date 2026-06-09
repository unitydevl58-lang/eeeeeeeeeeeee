using System.Threading.Tasks;
using UnityEngine;
using Parabox.CSG;

namespace HoloLensApp.Interaction.CSG
{
    /// <summary>
    /// pb_CSG köprüsü.
    ///
    /// pb_CSG, çalıştırdığı GameObject'in KÖKÜNDE tek bir MeshFilter bekler.
    /// Bizim voxel mimarimizde MeshFilter'lar CHILD objelerde bulunur.
    ///
    /// Bu sınıf, CSG işlemi öncesinde her iki objenin child mesh'lerini birleştirerek
    /// tek bir MeshFilter'ı olan geçici bir proxy oluşturur, CSG'yi bu proxy üzerinde
    /// çalıştırır ve proxy'yi temizler.
    /// </summary>
    public class PbCSGProvider : MonoBehaviour, ICSGProvider
    {
        public Task<Mesh> PerformCSGAsync(GameObject objA, GameObject objB, CSGOperationType operationType)
        {
            // pb_CSG Unity API'lerini Main Thread'de senkron çalıştırıyor.
            // Task.FromResult ile async arayüzü karşılıyoruz.

            // ── 1. Her iki obje için proxy oluştur ───────────────────────────
            GameObject proxyA = null;
            GameObject proxyB = null;
            Mesh       resultMesh = null;

            try
            {
                proxyA = BuildProxy(objA);
                proxyB = BuildProxy(objB);

                if (proxyA == null || proxyB == null)
                {
                    Debug.LogError("[PbCSGProvider] Proxy oluşturulamadı — mesh yok.");
                    return Task.FromResult<Mesh>(null);
                }

                // ── 2. CSG işlemi ────────────────────────────────────────────
                Model model = null;
                switch (operationType)
                {
                    case CSGOperationType.Union:
                        model = Parabox.CSG.CSG.Union(proxyA, proxyB);
                        break;
                    case CSGOperationType.Intersection:
                        model = Parabox.CSG.CSG.Intersect(proxyA, proxyB);
                        break;
                    case CSGOperationType.Subtraction:
                        model = Parabox.CSG.CSG.Subtract(proxyA, proxyB);
                        break;
                }

                if (model != null && model.mesh != null && model.mesh.vertexCount > 0)
                    resultMesh = model.mesh;
                else
                    Debug.LogWarning("[PbCSGProvider] CSG sonucu boş veya null.");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[PbCSGProvider] CSG istisnası: {ex.Message}");
            }
            finally
            {
                // ── 3. Proxy'leri temizle ─────────────────────────────────────
                if (proxyA != null) Destroy(proxyA);
                if (proxyB != null) Destroy(proxyB);
            }

            return Task.FromResult(resultMesh);
        }

        // ── Yardımcı: Tüm child mesh'leri birleştirip proxy oluştur ──────────

        /// <summary>
        /// Verilen GameObject'in kendisindeki ve tüm child'larındaki MeshFilter'lardan
        /// dünya uzayına dönüştürülmüş birleşik bir mesh oluşturur.
        /// Sonuç; kökte tek MeshFilter + tek MeshRenderer olan bir geçici proxy'dir.
        /// </summary>
        private static GameObject BuildProxy(GameObject source)
        {
            if (source == null) return null;

            MeshFilter[] filters = source.GetComponentsInChildren<MeshFilter>(includeInactive: true);
            if (filters == null || filters.Length == 0)
            {
                Debug.LogError($"[PbCSGProvider] '{source.name}' ve child'larında MeshFilter bulunamadı.");
                return null;
            }

            var combines = new System.Collections.Generic.List<CombineInstance>(filters.Length);

            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;

                combines.Add(new CombineInstance
                {
                    mesh      = mf.sharedMesh,
                    // Child'ın dünya → source'un local uzayına dönüştürülmüş matris
                    transform = source.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix
                });
            }

            if (combines.Count == 0) return null;

            // Birleşik mesh
            Mesh combined = new Mesh();
            combined.name = $"Combined_{source.name}";
            combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; // 65k üzeri vertex desteği
            combined.CombineMeshes(combines.ToArray(), mergeSubMeshes: true, useMatrices: true);
            combined.RecalculateNormals();
            combined.RecalculateBounds();

            // Proxy GameObject — pozisyon/rotasyon source ile aynı (pb_CSG transform okur)
            GameObject proxy = new GameObject($"_CSGProxy_{source.name}");
            proxy.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            proxy.transform.localScale = source.transform.localScale;

            MeshFilter  proxyMF = proxy.AddComponent<MeshFilter>();
            proxyMF.sharedMesh  = combined;

            // pb_CSG MeshRenderer'ı da kontrol ediyor olabilir — minimal ekle
            MeshRenderer proxyMR = proxy.AddComponent<MeshRenderer>();
            // Orijinal rendererdan materyal al (optional ama güvenli)
            MeshRenderer srcMR = source.GetComponentInChildren<MeshRenderer>();
            if (srcMR != null)
                proxyMR.sharedMaterial = srcMR.sharedMaterial;

            return proxy;
        }
    }
}
