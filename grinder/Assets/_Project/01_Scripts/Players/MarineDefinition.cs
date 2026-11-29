using UnityEngine;

namespace Meatgrinder.Players
{
    [CreateAssetMenu(menuName = "MEATGRINDER/Marine presentation")]
    public sealed class MarineDefinition : ScriptableObject
    {
        [SerializeField] int characterId;
        [SerializeField] string displayName;
        [SerializeField] GameObject visualPrefab;
        public int CharacterId => characterId;
        public string DisplayName => displayName;
        public GameObject VisualPrefab => visualPrefab;
        static readonly MarineDefinition[] cached = new MarineDefinition[4];
        public static MarineDefinition Get(int index)
        {
            if (index < 0 || index >= cached.Length) return null;
            return cached[index] != null ? cached[index] : cached[index] = Resources.Load<MarineDefinition>("Marines/Marine" + (index + 1).ToString("00"));
        }
    }
}
