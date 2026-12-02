using UnityEngine;

namespace PitLaneDreams.Livery
{
    /// <summary>
    /// Builds a livery texture and feeds it (via MaterialPropertyBlock) to every renderer slot that uses
    /// <see cref="templateMaterial"/>. Used on the car, crew and pit-equipment prefabs.
    /// Call <see cref="SetLivery"/> / <see cref="Apply"/> after changing the data at runtime.
    /// </summary>
    [ExecuteAlways]
    public class LiveryApplier : MonoBehaviour
    {
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int MainTex = Shader.PropertyToID("_MainTex");

        public LiveryAtlas atlas;
        [Tooltip("Optional team asset; when set its livery is used instead of the inline data")]
        public TeamLivery team;
        public LiveryData data = new LiveryData();
        [Tooltip("Material on the model that should receive the livery texture")]
        public Material templateMaterial;

        Texture2D _texture;
        MaterialPropertyBlock _block;

        public LiveryData Current => team ? team.livery : data;
        public Texture2D Texture => _texture;

        void OnEnable() => Apply();

        public void SetLivery(LiveryData livery)
        {
            team = null;
            data = livery.Clone();
            Apply();
        }

        [ContextMenu("Apply Livery")]
        public void Apply()
        {
            if (!atlas || !templateMaterial || atlas.baseTextures == null || atlas.baseTextures.Length == 0) return;
            if (atlas.baseTextures[0] == null || !atlas.baseTextures[0].isReadable)
            {
                Debug.LogWarning($"[Livery] {atlas.name}: livery layers must be Read/Write enabled (reimport Art/Livery).", this);
                return;
            }
            _texture = LiveryBuilder.Build(atlas, Current, _texture);
            _texture.hideFlags = HideFlags.DontSave;
            _block ??= new MaterialPropertyBlock();

            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != templateMaterial) continue;
                    r.GetPropertyBlock(_block, i);
                    _block.SetTexture(BaseMap, _texture);
                    _block.SetTexture(MainTex, _texture);
                    r.SetPropertyBlock(_block, i);
                }
            }
        }

        void OnDestroy()
        {
            if (_texture) DestroyImmediate(_texture);
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this && isActiveAndEnabled) Apply();
            };
        }
#endif
    }
}
