using UnityEngine;

namespace Meatgrinder.Presentation
{
    [CreateAssetMenu(menuName = "MEATGRINDER/Map atmosphere")]
    public sealed class MapAtmosphereProfile : ScriptableObject
    {
        // Art-direction defaults, PENDIENTE: visual/performance approval on target hardware.
        public Color FogColor = new(.18f, .2f, .16f);
        public Color HeightColor = new(.55f, .58f, .53f);
        [Range(0, .03f)] public float FogDensity = .004f;
        [Min(1)] public float HeightBlend = 40;
        [Range(0, .3f)] public float DensityVariation = .08f;
        [Min(1)] public float WeatherPeriod = 35;
        public bool VolumetricMist = true;
    }
}
