using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ChugHaul.Core;

namespace ChugHaul.View
{
    // Opens when a line is clicked, so the player sees what they're buying before paying:
    //  - line not bought: its stops, price, monthly maintenance and terrain -> Buy line
    //  - bought, no train: the train's price and maintenance, and that it may go into debt -> Buy train
    //  - has a train: where the train is
    // Prices come from Core (GetLinePrice) and EconomyConfig; Core decides every purchase. After a
    // purchase the prompt stays open and moves on to the next step.
    public class BuyPrompt : MonoBehaviour
    {
        [SerializeField] TMP_Text title;
        [SerializeField] TMP_Text body;      // rich text, built in code
        [SerializeField] Button buyButton;   // its TMP_Text shows "Buy line" / "Buy train"; hidden when there's nothing to buy
        [SerializeField] Button closeButton;
        [SerializeField] Toggle autoToggle;

        // Raised after every purchase attempt, so the HUD can explain a refusal.
        public event Action<int, BuyResult> PurchaseAttempted;

        // Raised only when the player closes the prompt (Esc or Close), so the line can be deselected.
        // Not raised by Close() itself, which the bootstrap calls when something else gets selected.
        public event Action Dismissed;

        Economy economy;
        EconomyConfig config;
        Line line;

        public void Init(Economy economy, EconomyConfig config)
        {
            this.economy = economy;
            this.config = config;
            buyButton.onClick.AddListener(Buy);
            closeButton.onClick.AddListener(Dismiss);
            if (autoToggle != null) autoToggle.onValueChanged.AddListener(SetAuto);
            gameObject.SetActive(false);
        }

        public void Open(Line line)
        {
            this.line = line;
            gameObject.SetActive(true); // OnEnable subscribes to Core
            Refresh();
        }

        public void Close()
        {
            gameObject.SetActive(false); // OnDisable unsubscribes
            line = null;
        }

        void Dismiss()
        {
            Close();
            Dismissed?.Invoke();
        }

        void OnEnable()
        {
            if (economy == null) return;
            economy.LineActivated += OnLineChanged;
            economy.TrainBought += OnTrainChanged;
            economy.TrainDeparted += OnTrainChanged;
            economy.TrainArrived += OnTrainArrived;
            economy.TrainRepossessed += OnTrainChanged;
            economy.AutoRepeatChanged += OnTrainChanged;
        }

        void OnDisable()
        {
            if (economy == null) return;
            economy.LineActivated -= OnLineChanged;
            economy.TrainBought -= OnTrainChanged;
            economy.TrainDeparted -= OnTrainChanged;
            economy.TrainArrived -= OnTrainArrived;
            economy.TrainRepossessed -= OnTrainChanged;
            economy.AutoRepeatChanged -= OnTrainChanged;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !QuitDialog.TakesEscape)
                Dismiss();
        }

        void OnLineChanged(Line changed) { if (line != null && changed == line) Refresh(); }
        void OnTrainChanged(Train train) { if (line != null && train.Line == line) Refresh(); }
        void OnTrainArrived(Train train, DeliveryResult result) => OnTrainChanged(train);

        // Line not bought: buy it. Bought: buy its train. Core checks everything (coins, debt, ...).
        void Buy()
        {
            if (line == null) return;

            int id = line.Id;
            BuyResult result = line.IsActive ? economy.TryBuyTrain(id) : economy.TryBuyLine(id);
            PurchaseAttempted?.Invoke(id, result);
            // On Ok, LineActivated or TrainBought moves the prompt on to its next step.
        }

        void SetAuto(bool on)
        {
            if (line != null) economy.SetAutoRepeat(line.Id, on);
        }

        void RefreshAutoToggle(Train train)
        {
            if (autoToggle == null) return;

            autoToggle.gameObject.SetActive(train != null);
            autoToggle.SetIsOnWithoutNotify(train != null && train.AutoRepeat);
        }

        void Refresh()
        {
            Train train = line.IsActive ? economy.GetTrain(line.Id) : null;
            RefreshAutoToggle(train);

            title.text = $"Line {line.Id}";

            var text = new StringBuilder();
            text.AppendLine(string.Join(" → ", line.Stops.Select(s => s.Name)));
            text.AppendLine();

            if (!line.IsActive)
            {
                text.AppendLine($"Price: {economy.GetLinePrice(line)} coins");
                text.AppendLine($"Maintenance: {economy.GetLineMaintenance(line)} coins / month");
                ShowBuyButton("Buy line");
            }
            else if (train == null)
            {
                text.AppendLine($"Line maintenance: {economy.GetLineMaintenance(line)} coins / month");
                text.AppendLine($"Train: {config.TrainPrice} coins, then {config.TrainMaintenance} coins / month");
                text.AppendLine("A train may take you below 0 coins. While you're below 0, nothing else can be bought.");
                ShowBuyButton("Buy train");
            }
            else
            {
                text.AppendLine($"Line maintenance: {economy.GetLineMaintenance(line)} coins / month");
                text.AppendLine(TrainText(train));
                buyButton.gameObject.SetActive(false);
            }

            AppendTerrain(text);
            body.text = text.ToString().TrimEnd();
        }

        void ShowBuyButton(string label)
        {
            buyButton.gameObject.SetActive(true);
            buyButton.GetComponentInChildren<TMP_Text>().text = label;
        }

        static string TrainText(Train train)
        {
            string where = train.State == TrainState.AtStop
                ? $"waiting at {train.CurrentStop.Name}"
                : $"travelling to {train.Destination.Name} with {train.Cargo.Count} wagons";
            return $"Train: {where}\nCapacity: {train.Capacity} wagons";
        }

        // Climbs and water crossings, straight from the segment data. Climbs slow heavy trains going
        // up; both make the line cost more to buy and to run (Core's Terrain decides by how much).
        void AppendTerrain(StringBuilder text)
        {
            var terrain = new List<string>();
            foreach (Segment seg in line.Segments)
            {
                int climb = seg.Climb(seg.From); // how much higher seg.To is than seg.From
                if (climb != 0)
                {
                    Node low = climb > 0 ? seg.From : seg.To;
                    Node high = climb > 0 ? seg.To : seg.From;
                    terrain.Add($"{low.Name} → {high.Name}: climbs {Math.Abs(climb)}");
                }
                if (seg.CrossesWater)
                    terrain.Add($"{seg.From.Name} – {seg.To.Name}: crosses water");
            }

            text.AppendLine().AppendLine("<b>Terrain</b>");
            if (terrain.Count == 0) text.AppendLine("Flat, no water");
            foreach (string entry in terrain) text.AppendLine(entry);
        }
    }
}
