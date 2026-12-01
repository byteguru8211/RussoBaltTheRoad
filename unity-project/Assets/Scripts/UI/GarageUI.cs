using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GarageUI : MonoBehaviour
{
    private Canvas canvas;
    private Text vehicleName;
    private Text vehicleStats;
    private Text gearDescriptionText;
    private Text priceText;
    private Text creditsText;
    private Text routeStatus;
    private Text nitroText;
    private Text wheelNameText;
    private GarageVehicleViewerUI preview;
    private Button buyButton;
    private Button nitroButton;
    private Button wheelActionButton;
    private Button wheelPreviousButton;
    private Button wheelNextButton;
    private string selectedVehicle = "russo_balt_c24_55";
    private string selectedTrack;
    private int wheelIndex;
    private readonly Dictionary<string, Button> vehicleButtons = new Dictionary<string, Button>();
    private readonly Dictionary<string, Button> trackButtons = new Dictionary<string, Button>();
    private readonly Dictionary<string, Text> trackStateLabels = new Dictionary<string, Text>();

    private void Start()
    {
        selectedVehicle = GameManager.Instance.SelectedVehicleId;
        selectedTrack = GameManager.Instance.SelectedTrackId;
        wheelIndex = IndexOfWheel(GameManager.Instance.GetEquippedWheel(selectedVehicle));
        Build();
    }

    private void Build()
    {
        canvas = UIUtils.CreateCanvas("GarageCanvas", 20);
        UIUtils.Background(canvas.transform, "UI/Era", Color.white);
        UIUtils.Scrim(canvas.transform, "Shade", new Color(0.015f, 0.030f, 0.024f, 0.88f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        UIUtils.Button(canvas.transform, "Back", "←  Назад", new Vector2(0.04f, 0.89f), new Vector2(0.15f, 0.97f), Vector2.zero, Vector2.zero, () => SceneManager.LoadScene("MainMenu"), 24);
        UIUtils.Text(canvas.transform, "Title", "Гараж", 54, UITheme.Cream, TextAnchor.MiddleLeft, new Vector2(0.17f, 0.88f), new Vector2(0.55f, 0.97f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        creditsText = UIUtils.Text(canvas.transform, "Credits", "", 24, UITheme.Brass, TextAnchor.MiddleRight, new Vector2(0.61f, 0.89f), new Vector2(0.83f, 0.96f), Vector2.zero, Vector2.zero);
        UIUtils.Button(canvas.transform, "Profile", "Профиль", new Vector2(0.85f, 0.89f), new Vector2(0.96f, 0.97f), Vector2.zero, Vector2.zero, () => ProfileUI.Show(canvas), 22);
        UIUtils.Panel(canvas.transform, "HeaderRule", UITheme.Brass, new Vector2(0.04f, 0.865f), new Vector2(0.96f, 0.87f), Vector2.zero, Vector2.zero, false);

        UIUtils.Text(canvas.transform, "GarageLabel", "АВТОМОБИЛИ  /  1912", 20, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.04f, 0.815f), new Vector2(0.29f, 0.855f), Vector2.zero, Vector2.zero);
        float top = 0.805f;
        foreach (VehicleCatalog.VehicleInfo card in VehicleCatalog.All)
        {
            Button button = UIUtils.Button(canvas.transform, card.id, $"{card.year}  ·  {card.name}", new Vector2(0.04f, top - 0.075f), new Vector2(0.29f, top), Vector2.zero, Vector2.zero, () => SelectVehicle(card), 20);
            Text label = button.transform.Find("Label").GetComponent<Text>();
            label.alignment = TextAnchor.MiddleLeft;
            label.rectTransform.anchorMin = new Vector2(0.21f, 0.43f);
            label.rectTransform.anchorMax = new Vector2(0.98f, 0.96f);
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = new Vector2(-8f, 0f);
            RectTransform portraitRect = UIUtils.Rect(button.transform, "Portrait", new Vector2(0.01f, 0.07f), new Vector2(0.19f, 0.93f), Vector2.zero, Vector2.zero);
            VehiclePortraitUI portrait = portraitRect.gameObject.AddComponent<VehiclePortraitUI>();
            portrait.SetVehicle(card.id);
            UIUtils.Text(button.transform, "Spec", $"{card.power}  ·  {card.gearbox}", 14, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.21f, 0.06f), new Vector2(0.98f, 0.41f), Vector2.zero, Vector2.zero);
            vehicleButtons[card.id] = button;
            top -= 0.088f;
        }

        UIUtils.Card(canvas.transform, "Preview", UITheme.Dark, new Vector2(0.32f, 0.43f), new Vector2(0.66f, 0.81f), Vector2.zero, Vector2.zero);
        UIUtils.Text(canvas.transform, "PreviewKicker", "РИГСКАЯ МАСТЕРСКАЯ  ·  ЛКМ — ВРАЩЕНИЕ", 15, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.34f, 0.765f), new Vector2(0.64f, 0.795f), Vector2.zero, Vector2.zero);
        RectTransform previewRect = UIUtils.Rect(canvas.transform, "VehicleViewer", new Vector2(0.335f, 0.455f), new Vector2(0.645f, 0.755f), Vector2.zero, Vector2.zero);
        preview = previewRect.gameObject.AddComponent<GarageVehicleViewerUI>();
        UIUtils.Panel(canvas.transform, "PreviewRule", new Color(0.77f, 0.63f, 0.36f, 0.32f), new Vector2(0.35f, 0.445f), new Vector2(0.63f, 0.448f), Vector2.zero, Vector2.zero, false);
        vehicleName = UIUtils.Text(canvas.transform, "VehicleName", "", 34, UITheme.Cream, TextAnchor.MiddleLeft, new Vector2(0.32f, 0.355f), new Vector2(0.66f, 0.415f), Vector2.zero, Vector2.zero, UITheme.TitleFont);

        UIUtils.Card(canvas.transform, "Specs", UITheme.Panel, new Vector2(0.68f, 0.345f), new Vector2(0.96f, 0.81f), Vector2.zero, Vector2.zero);
        vehicleStats = UIUtils.Text(canvas.transform, "VehicleStats", "", 18, UITheme.Cream, TextAnchor.UpperLeft, new Vector2(0.70f, 0.64f), new Vector2(0.94f, 0.78f), Vector2.zero, Vector2.zero);
        gearDescriptionText = UIUtils.Text(canvas.transform, "GearDescription", "", 15, UITheme.Muted, TextAnchor.UpperLeft, new Vector2(0.70f, 0.585f), new Vector2(0.94f, 0.635f), Vector2.zero, Vector2.zero);
        priceText = UIUtils.Text(canvas.transform, "Price", "", 18, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.70f, 0.53f), new Vector2(0.82f, 0.58f), Vector2.zero, Vector2.zero);
        buyButton = UIUtils.Button(canvas.transform, "SelectBuy", "Выбрать", new Vector2(0.82f, 0.52f), new Vector2(0.95f, 0.585f), Vector2.zero, Vector2.zero, SelectOrBuy, 19);

        nitroText = UIUtils.Text(canvas.transform, "NitroStatus", "", 16, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.70f, 0.465f), new Vector2(0.82f, 0.515f), Vector2.zero, Vector2.zero);
        nitroButton = UIUtils.Button(canvas.transform, "BuyNitro", "Купить nitro", new Vector2(0.82f, 0.455f), new Vector2(0.95f, 0.52f), Vector2.zero, Vector2.zero, BuyNitro, 18);

        wheelPreviousButton = UIUtils.Button(canvas.transform, "WheelPrevious", "←", new Vector2(0.70f, 0.405f), new Vector2(0.745f, 0.455f), Vector2.zero, Vector2.zero, () => CycleWheel(-1), 20);
        wheelNameText = UIUtils.Text(canvas.transform, "WheelName", "", 14, UITheme.Cream, TextAnchor.MiddleCenter, new Vector2(0.745f, 0.405f), new Vector2(0.905f, 0.455f), Vector2.zero, Vector2.zero);
        wheelNextButton = UIUtils.Button(canvas.transform, "WheelNext", "→", new Vector2(0.905f, 0.405f), new Vector2(0.95f, 0.455f), Vector2.zero, Vector2.zero, () => CycleWheel(1), 20);
        wheelActionButton = UIUtils.Button(canvas.transform, "WheelAction", "Установлено", new Vector2(0.70f, 0.35f), new Vector2(0.95f, 0.395f), Vector2.zero, Vector2.zero, BuyOrEquipWheel, 17);
        UIUtils.Button(canvas.transform, "PaintVehicle", "Покрасить (следующий цвет)", new Vector2(0.70f, 0.27f), new Vector2(0.95f, 0.315f), Vector2.zero, Vector2.zero, PaintVehicle, 17);

        // Color selection swatches: click to paint the body directly.
        string[] colorNames = { "Белый", "Красный", "Синий", "Зелёный", "Чёрный", "Жёлтый" };
        Color[] colorValues =
        {
            Color.white,
            new Color(0.72f, 0.18f, 0.16f),
            new Color(0.16f, 0.28f, 0.62f),
            new Color(0.18f, 0.42f, 0.22f),
            new Color(0.12f, 0.12f, 0.14f),
            new Color(0.72f, 0.58f, 0.24f)
        };
        for (int i = 0; i < 6; i++)
        {
            int colorIndex = i;
            float left = 0.70f + i * 0.0415f;
            Button swatch = UIUtils.Button(canvas.transform, $"ColorSwatch{i}", colorNames[i], new Vector2(left, 0.21f), new Vector2(left + 0.038f, 0.255f), Vector2.zero, Vector2.zero, () => PaintColor(colorIndex), 9);
            UIUtils.SetButtonColor(swatch, colorValues[i]);
        }

        UIUtils.Text(canvas.transform, "TrackTitle", "МАРШРУТ", 20, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.04f, 0.31f), new Vector2(0.30f, 0.35f), Vector2.zero, Vector2.zero);
        routeStatus = UIUtils.Text(canvas.transform, "RouteStatus", "", 18, UITheme.Muted, TextAnchor.MiddleRight, new Vector2(0.34f, 0.31f), new Vector2(0.96f, 0.35f), Vector2.zero, Vector2.zero);
        List<TrackData> tracks = GameManager.GetTracks();
        for (int i = 0; i < tracks.Count; i++)
        {
            int column = i % 4;
            int row = i / 4;
            float left = 0.04f + column * 0.15f;
            float bottom = 0.225f - row * 0.062f;
            AddTrackButton(tracks[i], new Vector2(left, bottom), new Vector2(left + 0.14f, bottom + 0.052f));
        }
        UIUtils.Button(canvas.transform, "Start", "НА СТАРТ  →", new Vector2(0.68f, 0.055f), new Vector2(0.96f, 0.14f), Vector2.zero, Vector2.zero, StartRace, 30);
        UIUtils.Button(canvas.transform, "Modes", "Все форматы заезда", new Vector2(0.32f, 0.055f), new Vector2(0.64f, 0.14f), Vector2.zero, Vector2.zero, () =>
        {
            GameManager.Instance.SelectedTrackId = selectedTrack;
            RaceSelectionUI.Show(canvas);
        }, 20);
        UIUtils.Text(canvas.transform, "Footer", "RUSSO-BALT THE ROAD  ·  1909—1914", 17, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.04f, 0.055f), new Vector2(0.28f, 0.10f), Vector2.zero, Vector2.zero);
        UpdateSelection();
    }

    private void AddTrackButton(TrackData track, Vector2 min, Vector2 max)
    {
        Button button = UIUtils.Button(canvas.transform, track.id, track.displayName, min, max, Vector2.zero, Vector2.zero, () => SelectTrack(track.id), 13);
        Text label = button.transform.Find("Label").GetComponent<Text>();
        label.rectTransform.anchorMin = new Vector2(0f, 0.43f);
        label.rectTransform.anchorMax = new Vector2(1f, 0.96f);
        UIUtils.Text(button.transform, "Subtitle", track.Location, 9, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0f, 0.06f), new Vector2(1f, 0.41f), new Vector2(8f, 0f), new Vector2(-8f, 0f));
        Text state = UIUtils.Text(button.transform, "State", "", 9, UITheme.Brass, TextAnchor.MiddleRight, new Vector2(0.48f, 0.43f), new Vector2(0.97f, 0.91f), Vector2.zero, Vector2.zero);
        trackButtons[track.id] = button;
        trackStateLabels[track.id] = state;
    }

    private void SelectVehicle(VehicleCatalog.VehicleInfo card)
    {
        selectedVehicle = card.id;
        wheelIndex = IndexOfWheel(GameManager.Instance.GetEquippedWheel(card.id));
        UpdateSelection();
    }

    private void SelectTrack(string id)
    {
        if (!GameManager.Instance.IsTrackUnlocked(id))
        {
            routeStatus.text = GameManager.Instance.GetTrackUnlockRequirement(id);
            routeStatus.color = UITheme.Danger;
            return;
        }
        selectedTrack = id;
        GameManager.Instance.SelectedTrackId = id;
        TrackData track = GameManager.LoadTrack(id);
        routeStatus.text = $"{track.Location}  ·  {RaceTypeInfo.DisplayName(GameManager.Instance.SelectedRaceType)}";
        routeStatus.color = UITheme.Muted;
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        foreach (VehicleCatalog.VehicleInfo card in VehicleCatalog.All)
        {
            if (!vehicleButtons.TryGetValue(card.id, out Button button)) continue;
            bool selected = card.id == selectedVehicle;
            bool unlocked = GameManager.Instance.IsVehicleUnlocked(card.id);
            UIUtils.SetButtonColor(button, selected ? UITheme.Brass : UITheme.Panel);
            button.transform.Find("Label").GetComponent<Text>().color = selected ? UITheme.Dark : UITheme.Cream;
            button.transform.Find("Spec").GetComponent<Text>().color = selected ? UITheme.Dark : UITheme.Muted;
            button.transform.Find("Spec").GetComponent<Text>().text = unlocked ? $"{card.power}  ·  {card.gearbox}" : $"{card.power}  ·  {card.price} ₽";
        }
        foreach (var pair in trackButtons)
        {
            bool selected = pair.Key == selectedTrack;
            bool unlocked = GameManager.Instance.IsTrackUnlocked(pair.Key);
            UIUtils.SetButtonColor(pair.Value, selected && unlocked ? UITheme.Brass : UITheme.Panel);
            pair.Value.transform.Find("Label").GetComponent<Text>().color = unlocked ? (selected ? UITheme.Dark : UITheme.Cream) : UITheme.Muted;
            pair.Value.transform.Find("Subtitle").GetComponent<Text>().color = unlocked ? (selected ? UITheme.Dark : UITheme.Muted) : UITheme.Muted;
            trackStateLabels[pair.Key].text = unlocked ? (selected ? "ВЫБРАН" : "ОТКРЫТ") : "ЗАКРЫТО";
            trackStateLabels[pair.Key].color = unlocked ? (selected ? UITheme.Dark : UITheme.Brass) : UITheme.Danger;
        }

        VehicleCatalog.VehicleInfo selectedCard = VehicleCatalog.Find(selectedVehicle);
        if (selectedCard == null) return;
        bool unlockedVehicle = GameManager.Instance.IsVehicleUnlocked(selectedCard.id);
        bool nitroInstalled = GameManager.Instance.HasNitro(selectedCard.id);
        vehicleName.text = $"{selectedCard.name} · {selectedCard.year}";
        vehicleStats.text = $"Мощность: {selectedCard.power}\nМасса: {selectedCard.mass}\nПривод: {selectedCard.drive}\nКоробка: {selectedCard.gearbox}\nСостояние: {(unlockedVehicle ? "Исправна" : "Требует покупки")}";
        gearDescriptionText.text = selectedCard.gearDescription;
        priceText.text = unlockedVehicle ? "В гараже" : $"{selectedCard.price} ₽";
        priceText.color = UITheme.Brass;
        buyButton.transform.Find("Label").GetComponent<Text>().text = unlockedVehicle ? (GameManager.Instance.SelectedVehicleId == selectedCard.id ? "Выбрана" : "Выбрать") : "Купить";
        nitroText.text = nitroInstalled ? "Nitro установлен" : $"Nitro · {selectedCard.nitroPrice} ₽";
        nitroText.color = nitroInstalled ? UITheme.Success : UITheme.Muted;
        nitroButton.transform.Find("Label").GetComponent<Text>().text = nitroInstalled ? "Установлено" : unlockedVehicle ? "Купить nitro" : "Нужен автомобиль";
        nitroButton.interactable = unlockedVehicle && !nitroInstalled;
        creditsText.text = $"Рубли: {GameManager.Instance.Profile.credits:F0}";
        UpdateWheelUI();
        preview.SetVehicle(selectedCard.id, WheelCatalog.All[wheelIndex].id);
        preview.SetBodyColor(GameManager.Instance.Settings != null ? GameManager.Instance.Settings.vehicleColorIndex : 0);
        if (string.IsNullOrEmpty(routeStatus.text))
        {
            TrackData track = GameManager.LoadTrack(selectedTrack);
            routeStatus.text = track != null ? $"{track.Location}  ·  {RaceTypeInfo.DisplayName(GameManager.Instance.SelectedRaceType)}" : "";
            routeStatus.color = UITheme.Muted;
        }
    }

    private void SelectOrBuy()
    {
        VehicleCatalog.VehicleInfo card = VehicleCatalog.Find(selectedVehicle);
        if (card == null) return;
        if (!GameManager.Instance.IsVehicleUnlocked(card.id) && !GameManager.Instance.TryPurchaseVehicle(card.id))
        {
            priceText.text = "Недостаточно рублей";
            priceText.color = UITheme.Danger;
            return;
        }
        GameManager.Instance.SelectVehicle(card.id);
        UpdateSelection();
    }

    private void BuyNitro()
    {
        if (!GameManager.Instance.IsVehicleUnlocked(selectedVehicle))
        {
            priceText.text = "Сначала купите автомобиль";
            priceText.color = UITheme.Danger;
            return;
        }
        if (!GameManager.Instance.TryPurchaseNitro(selectedVehicle))
        {
            nitroText.text = "Недостаточно рублей";
            nitroText.color = UITheme.Danger;
            return;
        }
        UpdateSelection();
    }

    private void CycleWheel(int direction)
    {
        int count = WheelCatalog.All.Count;
        wheelIndex = (wheelIndex + direction + count) % count;
        UpdateWheelUI();
        preview.SetWheel(WheelCatalog.All[wheelIndex].id);
    }

    private void UpdateWheelUI()
    {
        WheelCatalog.WheelInfo wheel = WheelCatalog.All[wheelIndex];
        bool owned = GameManager.Instance.Profile.unlockedWheels.Contains(wheel.id);
        bool equipped = GameManager.Instance.GetEquippedWheel(selectedVehicle) == wheel.id;
        wheelNameText.text = wheel.name;
        wheelNameText.color = owned ? UITheme.Cream : UITheme.Muted;
        wheelActionButton.transform.Find("Label").GetComponent<Text>().text = equipped ? "Установлено" : owned ? "Установить" : $"Купить · {wheel.price} ₽";
        wheelActionButton.interactable = !equipped;
        if (!owned)
            wheelActionButton.interactable = GameManager.Instance.IsVehicleUnlocked(selectedVehicle);
    }

    private void BuyOrEquipWheel()
    {
        WheelCatalog.WheelInfo wheel = WheelCatalog.All[wheelIndex];
        if (!GameManager.Instance.IsVehicleUnlocked(selectedVehicle))
        {
            wheelNameText.text = "Сначала купите автомобиль";
            wheelNameText.color = UITheme.Danger;
            return;
        }
        bool owned = GameManager.Instance.Profile.unlockedWheels.Contains(wheel.id);
        bool success = owned ? GameManager.Instance.TryEquipWheel(selectedVehicle, wheel.id) : GameManager.Instance.TryPurchaseWheel(wheel.id);
        if (!success)
        {
            wheelNameText.text = "Недостаточно рублей";
            wheelNameText.color = UITheme.Danger;
            return;
        }
        if (!owned)
            success = GameManager.Instance.TryEquipWheel(selectedVehicle, wheel.id);
        UpdateSelection();
    }

    private int IndexOfWheel(string id)
    {
        for (int i = 0; i < WheelCatalog.All.Count; i++)
            if (WheelCatalog.All[i].id == id)
                return i;
        return 0;
    }

    private void PaintVehicle()
    {
        if (!GameManager.Instance.IsVehicleUnlocked(selectedVehicle))
            return;
        int current = GameManager.Instance.Settings != null ? GameManager.Instance.Settings.vehicleColorIndex : 0;
        int next = (current + 1) % 6;
        PaintColor(next);
    }

    private void PaintColor(int colorIndex)
    {
        if (!GameManager.Instance.IsVehicleUnlocked(selectedVehicle))
            return;
        if (!GameManager.Instance.TryPaintVehicle(selectedVehicle, colorIndex))
        {
            priceText.text = "Недостаточно рублей";
            priceText.color = UITheme.Danger;
            return;
        }
        preview.SetBodyColor(colorIndex);
        UpdateSelection();
    }

    private void StartRace()
    {
        if (!GameManager.Instance.IsVehicleUnlocked(selectedVehicle))
        {
            priceText.text = "Сначала купите автомобиль";
            priceText.color = UITheme.Danger;
            return;
        }
        if (!GameManager.Instance.IsTrackUnlocked(selectedTrack))
        {
            routeStatus.text = GameManager.Instance.GetTrackUnlockRequirement(selectedTrack);
            routeStatus.color = UITheme.Danger;
            return;
        }
        GameManager.Instance.SelectedVehicleId = selectedVehicle;
        GameManager.Instance.SelectRace(selectedTrack, GameManager.Instance.SelectedRaceType);
        GameManager.Instance.ResetRaceTransientState();
        SceneManager.LoadScene("PreRace");
    }
}
