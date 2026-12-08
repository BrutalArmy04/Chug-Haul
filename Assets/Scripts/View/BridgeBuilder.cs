using System.Collections.Generic;
using UnityEngine;
using ChugHaul.Core;

namespace ChugHaul.View
{
    // Puts bridges where a line's track crosses water. Core only says *that* a segment crosses water
    // (Segment.CrossesWater), not where, so the river is found in the scenery: water sits on the
    // Water layer with a collider, and the track is probed from above along each marked segment.
    // Bridge pieces cover each wet stretch plus a little of both banks, and show once the line is
    // bought. Data and scenery that disagree are reported as warnings; a scene without any water
    // (scenery not placed yet) is left alone.
    public class BridgeBuilder : MonoBehaviour
    {
        const string WaterLayer = "Water";
        const float ProbeHeight = 50f; // rays start this high above the track and go straight down

        [SerializeField] GameObject bridgePrefab;     // pivot at its start, length along +Z
        [SerializeField] float bridgeLength = 1.7f;   // the prefab's length (the "L1.7" in its name)
        [SerializeField] float bankMargin = 0.3f;     // extra bridge on each side of the water
        [SerializeField] float probeSpacing = 0.1f;   // how finely the track is probed for water

        readonly List<GameObject> pieces = new List<GameObject>();

        public void Build(Line line, bool visible)
        {
            Clear();

            int layer = LayerMask.NameToLayer(WaterLayer);
            if (layer < 0 || bridgePrefab == null || bridgeLength <= 0f || probeSpacing <= 0f) return;
            int mask = 1 << layer;

            Physics.SyncTransforms();
            if (!Physics.CheckBox(Vector3.zero, Vector3.one * 10000f, Quaternion.identity, mask, QueryTriggerInteraction.Collide))
                return; // no water anywhere yet: nothing to place, nothing to check

            foreach (Segment seg in line.Segments)
            {
                Vector3 a = Pos(seg.From);
                Vector3 b = Pos(seg.To);
                List<(float from, float to)> wet = WetStretches(a, b, mask);

                if (seg.CrossesWater && wet.Count == 0)
                    Debug.LogWarning($"Line {line.Id}: {seg.From.Name} – {seg.To.Name} is marked as crossing water, but there is no water under its track.", this);
                else if (!seg.CrossesWater && wet.Count > 0)
                    Debug.LogWarning($"Line {line.Id}: {seg.From.Name} – {seg.To.Name} passes over water, but the data doesn't mark it as crossing water.", this);

                if (!seg.CrossesWater) continue;
                foreach (var (from, to) in wet)
                    PlaceBridge(a, b, from, to);
            }

            SetVisible(visible);
        }

        public void SetVisible(bool visible)
        {
            foreach (GameObject piece in pieces)
                if (piece != null) piece.SetActive(visible);
        }

        // Distances along a→b where the track is over water, as (start, end) stretches.
        List<(float, float)> WetStretches(Vector3 a, Vector3 b, int mask)
        {
            var stretches = new List<(float, float)>();
            float length = Vector3.Distance(a, b);
            if (length <= 0f) return stretches;

            Vector3 dir = (b - a) / length;
            int steps = Mathf.CeilToInt(length / probeSpacing);
            float runStart = -1f, lastWet = -1f;

            for (int i = 0; i <= steps; i++)
            {
                float d = length * i / steps;
                Vector3 above = a + dir * d + Vector3.up * ProbeHeight;
                bool isWet = Physics.Raycast(above, Vector3.down, ProbeHeight * 2f, mask, QueryTriggerInteraction.Collide);

                if (isWet)
                {
                    if (runStart < 0f) runStart = d;
                    lastWet = d;
                }
                else if (runStart >= 0f)
                {
                    stretches.Add((runStart, lastWet));
                    runStart = -1f;
                }
            }
            if (runStart >= 0f) stretches.Add((runStart, lastWet));

            return stretches;
        }

        // Enough whole pieces to cover the water and a margin of bank, centred on the crossing.
        void PlaceBridge(Vector3 a, Vector3 b, float wetFrom, float wetTo)
        {
            float length = Vector3.Distance(a, b);
            Vector3 dir = (b - a) / length;

            float start = Mathf.Max(0f, wetFrom - bankMargin);
            float end = Mathf.Min(length, wetTo + bankMargin);
            int count = Mathf.Max(1, Mathf.CeilToInt((end - start) / bridgeLength));
            float first = (start + end) * 0.5f - count * bridgeLength * 0.5f;

            Quaternion rotation = Quaternion.LookRotation(dir);
            for (int k = 0; k < count; k++)
            {
                Vector3 at = a + dir * (first + k * bridgeLength);
                pieces.Add(Instantiate(bridgePrefab, at, rotation, transform));
            }
        }

        void Clear()
        {
            foreach (GameObject piece in pieces)
                if (piece != null) Destroy(piece);
            pieces.Clear();
        }

        static Vector3 Pos(Node node) => new Vector3(node.X, 0f, node.Z);
    }
}
