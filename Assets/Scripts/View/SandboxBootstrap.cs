using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using ChugHaul.Core;

namespace ChugHaul.View
{
    // TEMPORARY: sandbox only. Stefan's GameBootstrap replaces this in the main scene.
    public class SandboxBootstrap : MonoBehaviour
    {
        [SerializeField] NodeSpawner nodeSpawner; // the art for each node kind, and its production feedback
        [SerializeField] GameObject lineClickablePrefab;
        [SerializeField] GameObject trainPrefab;
        [SerializeField] Transform trainsParent; // empty "Trains" object in the scene
        [SerializeField] SelectionController selection;
        [SerializeField] float endPadding = 2f; // how far before a stop's centre trains halt
        [SerializeField] CoinHud hud;
        [SerializeField] StationPanel stationPanel; // instance of Prefabs/UI/StationPanel under the HUD canvas
        [SerializeField] NodePanel nodePanel;       // instance of Prefabs/UI/NodePanel under the HUD canvas
        [SerializeField] BuyPrompt buyPrompt;       // instance of Prefabs/UI/BuyPrompt under the HUD canvas
        GameState state;
        Network network;
        EconomyConfig config; // shared with the panels, which show capacities and prices from it

        readonly Dictionary<int, LineView> views = new Dictionary<int, LineView>();
        readonly Dictionary<Train, GameObject> trainViews = new Dictionary<Train, GameObject>();
        Economy economy; // field so OnDestroy can see it
        System.Action<Line> onLineActivated; // field so we can unsubscribe

        void Start()
        {
            config = new EconomyConfig();
            state = new GameState(config.StartingCoins);
            network = TestMap.Create();
            economy = new Economy(state, network, config);

            // Before the first Tick: the production feedback must see the first stall events.
            foreach (var node in network.Nodes)
                nodeSpawner.Spawn(node, network, economy);

            foreach (var line in network.Lines)
            {
                var go = Instantiate(lineClickablePrefab);
                go.name = $"Line_{line.Id}";
                var view = go.GetComponent<LineView>();
                view.Init(line);
                views[line.Id] = view;
            }

            onLineActivated = activatedLine => views[activatedLine.Id].OnActivated();
            economy.LineActivated += onLineActivated;
            economy.TrainBought += SpawnTrain;
            economy.TrainRepossessed += RemoveTrain;
            economy.TrainMoved += RenameTrain;
            economy.TrainDeparted += OnTestDeparted;  // TEMPORARY test
            economy.TrainArrived += OnTestArrived;    // TEMPORARY test

            hud.Init(state, economy);

            buyPrompt.Init(economy, config);
            buyPrompt.PurchaseAttempted += hud.ShowPurchaseResult;
            stationPanel.Init(economy);
            stationPanel.DispatchAttempted += hud.ShowDispatchResult;
            stationPanel.MoveAttempted += hud.ShowMoveResult;
            nodePanel.Init(economy, config); // before the first Tick, so it sees every stall
            selection.SelectionChanged += OnSelectionChanged;
            buyPrompt.Dismissed += selection.ClearSelection;    // closing a panel deselects its line or train
            stationPanel.Dismissed += selection.ClearSelection;

            // The only Tick caller. Added last, so the first Tick runs on a fully set-up scene.
            gameObject.AddComponent<SimulationDriver>().Init(economy);
        }

        void SpawnTrain(Train train)
        {
            var go = Instantiate(trainPrefab, trainsParent);
            go.name = $"Train_{train.Line.Id}";
            go.GetComponent<TrainView>().Init(economy, train, endPadding);
            if (go.TryGetComponent(out WagonsView wagons)) wagons.Init(economy, train);
            trainViews[train] = go;
        }

        void RemoveTrain(Train train)
        {
            if (!trainViews.TryGetValue(train, out GameObject go)) return;
            trainViews.Remove(train);
            Destroy(go);
        }

        void RenameTrain(Train train, Line from)
        {
            if (trainViews.TryGetValue(train, out GameObject go)) go.name = $"Train_{train.Line.Id}";
        }

        // Clicking a waiting train opens its orders, a city or industry its info, a line its buy
        // prompt; any other click closes them. (Several trains can wait at one station, so a
        // station click shows the node, not a train.)
        void OnSelectionChanged(SelectableView selected)
        {
            Train train = selected is TrainView trainView ? economy.GetTrain(trainView.Id) : null;
            if (train != null && train.State == TrainState.AtStop) stationPanel.Open(train);
            else stationPanel.Close();

            Node node = selected is NodeView nodeView ? network.GetNode(nodeView.Id) : null;
            if (node != null) nodePanel.Open(node);
            else nodePanel.Close();

            Line line = selected is LineView lineView ? network.GetLine(lineView.Id) : null;
            if (line != null) buyPrompt.Open(line);
            else buyPrompt.Close();
        }

        // ---- TEMPORARY test keys: sandbox only (Stefan's GameBootstrap won't have them). ----
        // M: +500 coins.
        // F: cap the frame rate at 30 / 144 FPS. Every trip logs how long it took.
        // X: game speed 1x / 5x (production takes 10 s a unit).
        readonly Dictionary<Train, float> testDepartures = new Dictionary<Train, float>();

        void OnTestDeparted(Train train) => testDepartures[train] = Time.time;

        void OnTestArrived(Train train, DeliveryResult result)
        {
            if (testDepartures.TryGetValue(train, out float start))
                Debug.Log($"[test] Line {train.Line.Id}: trip to {train.CurrentStop.Name} took {Time.time - start:F2} s (FPS cap {Application.targetFrameRate})");
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || economy == null) return;

            if (keyboard.mKey.wasPressedThisFrame)
                state.Earn(500);

            if (keyboard.fKey.wasPressedThisFrame)
                Application.targetFrameRate = Application.targetFrameRate == 30 ? 144 : 30;

            if (keyboard.xKey.wasPressedThisFrame)
                Time.timeScale = Time.timeScale > 1f ? 1f : 5f;
        }
        // ---- end of TEMPORARY test keys ----

        void OnDestroy()
        {
            if (economy != null)
            {
                economy.LineActivated -= onLineActivated;
                economy.TrainBought -= SpawnTrain;
                economy.TrainRepossessed -= RemoveTrain;
                economy.TrainMoved -= RenameTrain;
                economy.TrainDeparted -= OnTestDeparted;  // TEMPORARY test
                economy.TrainArrived -= OnTestArrived;    // TEMPORARY test
            }
            Time.timeScale = 1f;                          // TEMPORARY test (X key)
            if (selection != null)
            {
                selection.SelectionChanged -= OnSelectionChanged;
                if (buyPrompt != null) buyPrompt.Dismissed -= selection.ClearSelection;
                if (stationPanel != null) stationPanel.Dismissed -= selection.ClearSelection;
            }
            if (buyPrompt != null) buyPrompt.PurchaseAttempted -= hud.ShowPurchaseResult;
            if (stationPanel != null)
            {
                stationPanel.DispatchAttempted -= hud.ShowDispatchResult;
                stationPanel.MoveAttempted -= hud.ShowMoveResult;
            }
        }
    }
}
