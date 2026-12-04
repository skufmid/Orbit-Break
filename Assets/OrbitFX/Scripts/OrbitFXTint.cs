using UnityEngine;

namespace OrbitFXKit
{
    // Recolours the listed (white-based) particle systems and lights, e.g. bullet-coloured impact sparks.
    public class OrbitFXTint : MonoBehaviour
    {
        public ParticleSystem[] targets;
        public Light[] lights;

        public void SetColor(Color c)
        {
            if (targets != null)
                foreach (var ps in targets)
                {
                    if (ps == null) continue;
                    var m = ps.main;
                    var a = m.startColor.color.a;
                    m.startColor = new Color(c.r, c.g, c.b, a);
                }
            if (lights != null)
                foreach (var l in lights) if (l != null) l.color = new Color(c.r, c.g, c.b);
        }
    }
}
