using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using ChugHaul.Core;

namespace ChugHaul.View
{
    // Builds the 3D object for each node: the prefab for its kind (a city's by its level, swapped
    // when it levels up; an industry's by the cargo it makes), a factory building beside cities that
    // have one (by what the factory makes), and the production feedback.
    // Every node gets a plain root that owns its NodeView, with the art as children, so clicking
    // works whatever the art: its colliders go on the Selectable layer, and art without a
    // collider gets one around its renderers.
    public class NodeSpawner : MonoBehaviour
    {
        [Serializable]
        struct CargoPrefab
        {
            public string cargo;      // what the building makes (CargoType.Name)
            public GameObject prefab;
        }

        sealed class City
        {
            public GameObject Root;
            public NodeView View;
            public GameObject Art;
            public GameObject Factory;
            public GameObject Marker;
            public Vector3 FactoryDirection;
        }

        const string SelectableLayer = "Selectable"; // the layer SelectionController raycasts against
        static readonly int LevelUpTrigger = Animator.StringToHash("LevelUp");

        [SerializeField] GameObject cityPrefab;
        [SerializeField] GameObject[] cityPrefabsByLevel;
        [SerializeField] CargoPrefab[] industryPrefabs;     // by what the industry makes: Grain → farm, Logs → forest, Ore → mine
        [SerializeField] GameObject fallbackIndustryPrefab; // for an industry without its own prefab yet

        [Header("Factories")]
        [SerializeField] CargoPrefab[] factoryPrefabs;      // by what the factory makes: Food → food plant, Lumber → sawmill
        [FormerlySerializedAs("factoryPrefab")]
        [SerializeField] GameObject fallbackFactoryPrefab;  // for a factory without its own prefab yet
        [SerializeField] float factoryDistance = 2.5f;      // at least this far from the city's centre, on the side with no track
        [SerializeField] float factoryMargin = 0.5f;

        [Header("Stalled marker")]
        [SerializeField] GameObject stalledMarkerPrefab;    // optional "!" while production is stalled
        [SerializeField] float stalledMarkerHeight = 2.5f;

        readonly Dictionary<int, City> cities = new Dictionary<int, City>();
        Economy economy;

        public NodeView Spawn(Node node, Network network, Economy economy)
        {
            if (this.economy == null)
            {
                this.economy = economy;
                economy.Growth.CityLeveledUp += OnCityLeveledUp;
            }

            var root = new GameObject($"Node_{node.Id}_{node.Name}");
            root.transform.SetPositionAndRotation(new Vector3(node.X, 0f, node.Z), Quaternion.identity);
            root.transform.SetParent(transform, true);

            GameObject art = Place(ArtFor(node, economy), root.transform, Vector3.zero);

            Vector3 direction = node.Factory != null ? FreeDirection(node, network) : Vector3.zero;
            GameObject factory = node.Factory != null
                ? Place(FactoryArtFor(node.Factory), root.transform, direction * factoryDistance)
                : null;
            if (factory != null)
                factory.transform.localPosition = direction * FactoryDistance(root, art, factory, direction);

            MakeClickable(root);
            var view = root.AddComponent<NodeView>();
            view.Init(node.Id);

            // After MakeClickable, so the "!" markers never catch clicks.
            if (node.Kind == NodeKind.Industry && art != null)
                AddFeedback(art, economy, node, ProductionFeedback.Source.Industry);
            GameObject marker = factory != null
                ? AddFeedback(factory, economy, node, ProductionFeedback.Source.Factory)
                : null;

            if (node.Kind == NodeKind.City)
            {
                cities[node.Id] = new City
                {
                    Root = root, View = view, Art = art, Factory = factory, Marker = marker,
                    FactoryDirection = direction
                };
            }

            return view;
        }

        void OnDestroy()
        {
            if (economy != null) economy.Growth.CityLeveledUp -= OnCityLeveledUp;
        }

        void OnCityLeveledUp(Node node, int level)
        {
            if (!cities.TryGetValue(node.Id, out City city) || city.Root == null) return;

            if (city.Art != null)
            {
                city.Art.SetActive(false);
                city.Art.transform.SetParent(null, true);
                Destroy(city.Art);
            }

            city.Art = Place(CityArtFor(level), city.Root.transform, Vector3.zero);

            if (city.Factory != null)
            {
                float distance = FactoryDistance(city.Root, city.Art, city.Factory, city.FactoryDirection);
                city.Factory.transform.localPosition = city.FactoryDirection * distance;
                if (city.Marker != null)
                    city.Marker.GetComponent<MarkerBob>().MoveTo(
                        city.Factory.transform.position + Vector3.up * stalledMarkerHeight);
            }

            MakeClickable(city.Root);
            city.View.RefreshTint();

            if (city.Art != null && city.Art.TryGetComponent(out Animator animator))
                animator.SetTrigger(LevelUpTrigger);
        }

        GameObject ArtFor(Node node, Economy economy)
        {
            if (node.Kind == NodeKind.City) return CityArtFor(economy.Growth.Level(node));
            if (node.Produces.Count == 0) return CityArtFor(1);

            GameObject art = Find(industryPrefabs, node.Produces[0].Name);
            if (art != null) return art;
            return fallbackIndustryPrefab != null ? fallbackIndustryPrefab : CityArtFor(1);
        }

        GameObject CityArtFor(int level)
        {
            if (cityPrefabsByLevel != null)
            {
                for (int i = Mathf.Min(level, cityPrefabsByLevel.Length) - 1; i >= 0; i--)
                    if (cityPrefabsByLevel[i] != null) return cityPrefabsByLevel[i];
            }
            return cityPrefab;
        }

        // Null (no building) only if neither the factory's product nor the fallback has a prefab.
        GameObject FactoryArtFor(Factory factory)
        {
            GameObject art = Find(factoryPrefabs, factory.Output.Name);
            return art != null ? art : fallbackFactoryPrefab;
        }

        static GameObject Find(CargoPrefab[] prefabs, string cargo)
        {
            if (prefabs == null) return null;
            foreach (CargoPrefab entry in prefabs)
                if (entry.cargo == cargo && entry.prefab != null) return entry.prefab;
            return null;
        }

        // An art prefab as a child of the node. Any SelectableView it brings is removed at once, so a
        // click on it finds the node's own NodeView on the root.
        static GameObject Place(GameObject prefab, Transform parent, Vector3 localOffset)
        {
            if (prefab == null) return null;

            GameObject art = Instantiate(prefab, parent);
            art.transform.localPosition = localOffset;
            foreach (SelectableView stray in art.GetComponentsInChildren<SelectableView>(true))
                DestroyImmediate(stray);
            return art;
        }

        float FactoryDistance(GameObject root, GameObject art, GameObject factory, Vector3 direction)
        {
            float clear = Reach(art, root.transform.position, direction)
                          + Reach(factory, factory.transform.position, -direction)
                          + factoryMargin;
            return Mathf.Max(factoryDistance, clear);
        }

        static float Reach(GameObject target, Vector3 pivot, Vector3 direction)
        {
            if (target == null) return 0f;

            float reach = 0f;
            foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;

                Bounds b = r.bounds;
                float along = Vector3.Dot(b.center - pivot, direction)
                              + Mathf.Abs(b.extents.x * direction.x) + Mathf.Abs(b.extents.z * direction.z);
                reach = Mathf.Max(reach, along);
            }
            return reach;
        }

        static void MakeClickable(GameObject root)
        {
            int layer = LayerMask.NameToLayer(SelectableLayer);
            if (layer < 0)
            {
                Debug.LogWarning($"No '{SelectableLayer}' layer: {root.name} can't be clicked.");
                return;
            }

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;

            root.TryGetComponent(out BoxCollider box);
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            {
                if (c == box) continue;
                if (box != null) Destroy(box);
                return;
            }

            // Art without a collider: one box around everything it draws.
            if (box == null) box = root.AddComponent<BoxCollider>();
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
            box.center = root.transform.InverseTransformPoint(bounds.center);
            box.size = bounds.size; // the root is never rotated or scaled
        }

        GameObject AddFeedback(GameObject target, Economy economy, Node node, ProductionFeedback.Source source)
        {
            GameObject marker = null;
            if (stalledMarkerPrefab != null)
            {
                // Not inside the node: the node's hover/selection tint colours everything under it,
                // and the marker shouldn't pulse with the building either.
                Vector3 above = target.transform.position + Vector3.up * stalledMarkerHeight;
                marker = Instantiate(stalledMarkerPrefab, above, Quaternion.identity, transform);
                marker.name = $"{target.transform.parent.name}_StalledMarker";
                if (!marker.TryGetComponent(out MarkerBob _)) marker.AddComponent<MarkerBob>();
            }

            target.AddComponent<ProductionFeedback>().Init(economy, node, source, marker);
            return marker;
        }

        // Of 16 directions round the node, the one furthest from every track leaving it,
        // so a factory building never sits on a line.
        static Vector3 FreeDirection(Node node, Network network)
        {
            var tracks = new List<Vector3>();
            foreach (Line line in network.LinesAt(node))
            {
                int i = line.IndexOf(node);
                if (i > 0) tracks.Add(Direction(node, line.Stops[i - 1]));
                if (i < line.Stops.Count - 1) tracks.Add(Direction(node, line.Stops[i + 1]));
            }

            Vector3 best = Vector3.back;
            float bestGap = -1f;
            for (int k = 0; k < 16; k++)
            {
                float angle = k * Mathf.PI / 8f;
                var candidate = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

                float gap = 180f;
                foreach (Vector3 track in tracks)
                    gap = Mathf.Min(gap, Vector3.Angle(candidate, track));

                if (gap > bestGap)
                {
                    bestGap = gap;
                    best = candidate;
                }
            }
            return best;
        }

        static Vector3 Direction(Node from, Node to) =>
            new Vector3(to.X - from.X, 0f, to.Z - from.Z).normalized;
    }
}
