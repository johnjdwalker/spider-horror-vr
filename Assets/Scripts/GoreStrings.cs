using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Sticky strings between a body and the limb that came off it.</summary>
public class GoreStrings : MonoBehaviour
{
    const int Points = 9;

    Transform from, to;
    LineRenderer[] lines;
    Vector3[] starts, ends;
    float[] snapAt, sag;
    float thickness;

    public void Begin(Transform body, Transform limb, Material stuff, bool cheese, float share)
    {
        from = body;
        to = limb;
        int count = cheese ? 5 : 4;
        thickness = (cheese ? 0.022f : 0.013f) * share;
        lines = new LineRenderer[count];
        starts = new Vector3[count];
        ends = new Vector3[count];
        snapAt = new float[count];
        sag = new float[count];
        for (int i = 0; i < count; i++)
        {
            starts[i] = Random.insideUnitSphere * (0.045f * share);
            ends[i] = Random.insideUnitSphere * (0.045f * share);
            snapAt[i] = cheese ? Random.Range(1.1f, 2.6f) : Random.Range(0.25f, 0.7f);
            sag[i] = Random.Range(0.1f, 0.32f);
            var line = new GameObject("String").AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = stuff;
            line.positionCount = Points;
            line.numCapVertices = 2;
            line.generateLightingData = true; // black without it
            line.shadowCastingMode = ShadowCastingMode.Off;
            // Thick where it sticks, thin in the middle
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.5f, 0.35f), new Keyframe(1f, 1f));
            lines[i] = line;
        }
        LateUpdate();
    }

    void LateUpdate()
    {
        if (from == null || to == null)
        {
            Destroy(gameObject);
            return;
        }
        float distance = Vector3.Distance(from.position, to.position);
        bool any = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i] == null) continue;
            if (distance > snapAt[i])
            {
                Destroy(lines[i].gameObject);
                lines[i] = null;
                continue;
            }
            any = true;
            float stretched = distance / snapAt[i];
            lines[i].widthMultiplier = thickness * Mathf.Lerp(1f, 0.25f, stretched);
            Vector3 a = from.position + starts[i], b = to.position + ends[i];
            float drop = sag[i] * Mathf.Sin(Mathf.PI * Mathf.Clamp01(stretched)) + 0.03f;
            for (int p = 0; p < Points; p++)
            {
                float t = p / (Points - 1f);
                lines[i].SetPosition(p, Vector3.Lerp(a, b, t) + Vector3.down * (drop * 4f * t * (1f - t)));
            }
        }
        if (!any) Destroy(gameObject);
    }
}
