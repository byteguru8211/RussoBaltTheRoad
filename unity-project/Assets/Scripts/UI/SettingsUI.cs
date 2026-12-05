using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class SettingsUI : MonoBehaviour
{
    private Canvas canvas;
    private Button[] cameraButtons;
    private GameObject keyBindingsPanel;
    private string rebindAction;
    private Button rebindButton;
    private Text keyHintText;
    private readonly Dictionary<string, Button> rebindButtons = new Dictionary<string, Button>();

    private static readonly (string id, string label)[] Actions =
    {
        ("throttle", "Газ"), ("brake", "Тормоз"), ("steerLeft", "Влево"), ("steerRight", "Вправо"),
        ("clutch", "Сцепление"), ("handbrake", "Ручник"), ("boost", "Ускорение"), ("reverse", "Задний ход"),
        ("startEngine", "Запуск двигателя"), ("reset", "Сброс"), ("camera", "Камера"), ("horn", "Сигнал"),
        ("pause", "Пауза"), ("gear1", "Передача 1"), ("gear2", "Передача 2"), ("gear3", "Передача 3"), ("gear4", "Передача 4")
    };

    public static void Show(Transform parent = null)
    {
        GameObject go = new GameObject("SettingsUI", typeof(SettingsUI));
        go.GetComponent<SettingsUI>().Build(parent);
    }

    private void Build(Transform parent)
    {
        canvas = parent != null ? parent.GetComponent<Canvas>() : UIUtils.CreateCanvas("SettingsCanvas", 70);
        if (parent == null)
            UIUtils.Panel(canvas.transform, "Shade", new Color(0.01f, 0.02f, 0.015f, 0.82f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        RectTransform panel = UIUtils.Panel(canvas.transform, "SettingsPanel", UITheme.Dark, new Vector2(0.22f, 0.05f), new Vector2(0.78f, 0.95f), Vector2.zero, Vector2.zero).rectTransform;
        UIUtils.Text(panel, "Title", "Настройки", 48, UITheme.Cream, TextAnchor.MiddleCenter, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -80), new Vector2(0, -20));
        SettingsData settings = GameManager.Instance.Settings;
        UIUtils.Text(panel, "NameLabel", "Имя гонщика", 22, UITheme.Cream, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -128), new Vector2(250, -100));
        UIUtils.InputField(panel, "PlayerName", GameManager.Instance.Profile.playerName, new Vector2(300, -136), v => GameManager.Instance.Profile.playerName = v);
        UIUtils.Slider(panel, "Master", "Общая громкость", settings.masterVolume, new Vector2(40, -185), v => { settings.masterVolume = v; AudioListener.volume = v; });
        UIUtils.Slider(panel, "Engine", "Двигатель", settings.engineVolume, new Vector2(40, -250), v => settings.engineVolume = v);
        UIUtils.Slider(panel, "Ambient", "Мир", settings.ambientVolume, new Vector2(40, -315), v => settings.ambientVolume = v);
        UIUtils.Slider(panel, "Music", "Музыка меню", settings.musicVolume, new Vector2(40, -380), v => settings.musicVolume = v);
        UIUtils.Slider(panel, "Steering", "Чувствительность руля", settings.steeringSensitivity, new Vector2(40, -445), v => settings.steeringSensitivity = v, 0.5f, 1.5f);
        UIUtils.Text(panel, "CameraLabel", "Камера", 22, UITheme.Cream, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -505), new Vector2(250, -477));
        string[] cameraNames = { "Погоня", "Капот", "Кокпит", "Кино", "Задняя" };
        cameraButtons = new Button[cameraNames.Length];
        const float cameraButtonWidth = 0.168f;
        const float cameraButtonStep = 0.183f;
        for (int i = 0; i < cameraNames.Length; i++)
        {
            int mode = i;
            float left = 0.06f + i * cameraButtonStep;
            cameraButtons[i] = UIUtils.Button(panel, "Camera_" + i, cameraNames[i], new Vector2(left, 0.40f), new Vector2(left + cameraButtonWidth, 0.455f), Vector2.zero, Vector2.zero, () =>
            {
                settings.cameraMode = (CameraMode)mode;
                GameManager.Instance.SelectCameraMode(mode);
                RefreshCameraButtons();
            }, 18);
        }
        RefreshCameraButtons();
        UIUtils.Toggle(panel, "Shake", "Тряска камеры", settings.cameraShake, new Vector2(40, -615), v => settings.cameraShake = v);
        UIUtils.Toggle(panel, "Clutch", "Помощь со сцеплением", settings.automaticClutch, new Vector2(40, -665), v => settings.automaticClutch = v);
        UIUtils.Toggle(panel, "Subtitles", "Субтитры", settings.subtitles, new Vector2(40, -715), v => settings.subtitles = v);
        UIUtils.Toggle(panel, "AutomaticTransmission", "Автоматическая коробка", settings.automaticTransmission, new Vector2(40, -765), v => settings.automaticTransmission = v);
        UIUtils.Button(panel, "Keys", "Клавиши", new Vector2(0.05f, 0.02f), new Vector2(0.48f, 0.10f), Vector2.zero, Vector2.zero, () => ShowKeyBindings(), 22);
        UIUtils.Button(panel, "Save", "Сохранить", new Vector2(0.52f, 0.02f), new Vector2(0.95f, 0.10f), Vector2.zero, Vector2.zero, () =>
        {
            GameManager.Instance.Profile.playerName = SaveSystem.NormalizePlayerName(GameManager.Instance.Profile.playerName);
            GameManager.Instance.Save();
            RefreshCameraButtons();
            if (parent == null)
            {
                Destroy(canvas.gameObject);
                Destroy(gameObject);
            }
            else
                Destroy(panel.gameObject);
        }, 26);
    }

    private void RefreshCameraButtons()
    {
        int activeMode = (int)GameManager.Instance.Settings.cameraMode;
        for (int i = 0; i < cameraButtons.Length; i++)
        {
            bool active = i == activeMode;
            UIUtils.SetButtonColor(cameraButtons[i], active ? UITheme.Brass : UITheme.Panel);
        }
    }

    private void ShowKeyBindings()
    {
        if (keyBindingsPanel != null) return;
        SettingsData settings = GameManager.Instance.Settings;
        keyBindingsPanel = new GameObject("KeyBindingsPanel");
        keyBindingsPanel.transform.SetParent(canvas.transform, false);
        RectTransform panelRect = keyBindingsPanel.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.18f, 0.06f);
        panelRect.anchorMax = new Vector2(0.82f, 0.94f);
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;
        Image background = keyBindingsPanel.AddComponent<Image>();
        background.color = UITheme.Dark;
        Outline outline = keyBindingsPanel.AddComponent<Outline>();
        outline.effectColor = new Color(0.77f, 0.63f, 0.36f, 0.42f);
        outline.effectDistance = new Vector2(2f, 2f);

        UIUtils.Text(keyBindingsPanel.transform, "Title", "Клавиши управления", 34, UITheme.Cream, TextAnchor.MiddleCenter,
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -52), new Vector2(0, -8));

        float y = -78f;
        foreach ((string id, string label) in Actions)
        {
            UIUtils.Text(keyBindingsPanel.transform, "Label_" + id, label, 18, UITheme.Cream, TextAnchor.MiddleLeft,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, y - 28), new Vector2(360, y));
            Key current = settings.GetKey(id, Key.None);
            Button button = UIUtils.Button(keyBindingsPanel.transform, "Key_" + id, KeyNames.Display(current),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(380, y - 30), new Vector2(700, y + 4), () =>
                {
                    rebindAction = id;
                    rebindButton = rebindButtons[id];
                    Text labelComponent = rebindButton.GetComponentInChildren<Text>();
                    if (labelComponent != null) labelComponent.text = "Нажмите...";
                }, 16);
            rebindButtons[id] = button;
            y -= 42f;
        }

        keyHintText = UIUtils.Text(keyBindingsPanel.transform, "KeyHint", "Каждая клавиша закрепляется только за одним действием.", 14, UITheme.Muted,
            TextAnchor.MiddleCenter, new Vector2(0.04f, 0.105f), new Vector2(0.96f, 0.145f), Vector2.zero, Vector2.zero);
        UIUtils.Button(keyBindingsPanel.transform, "CloseKeys", "Закрыть", new Vector2(0.35f, 0.02f), new Vector2(0.65f, 0.1f),
            Vector2.zero, Vector2.zero, () =>
            {
                if (keyBindingsPanel != null) Destroy(keyBindingsPanel);
                keyBindingsPanel = null;
                rebindAction = null;
                rebindButton = null;
            }, 22);
    }

    private void Update()
    {
        if (rebindAction == null || keyBindingsPanel == null) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        foreach (Key key in (Key[])Enum.GetValues(typeof(Key)))
        {
            if (key == Key.None) continue;
            if (!keyboard[key].wasPressedThisFrame) continue;
            SettingsData settings = GameManager.Instance.Settings;
            string action = rebindAction;
            Key previous = settings.GetKey(action, Key.None);
            string conflict = settings.AssignKey(action, key);
            if (conflict != null)
            {
                SetButtonLabel(conflict, previous != Key.None ? KeyNames.Display(previous) : "—");
                if (keyHintText != null)
                    keyHintText.text = $"Клавиша {KeyNames.Display(key)} была у «{LabelOf(conflict)}» — назначения поменялись местами.";
            }
            else
            {
                if (keyHintText != null)
                    keyHintText.text = $"«{LabelOf(action)}» → {KeyNames.Display(key)}.";
            }
            GameManager.Instance.Save();
            SetButtonLabel(action, KeyNames.Display(key));
            rebindAction = null;
            rebindButton = null;
            break;
        }
    }

    private static string LabelOf(string actionId)
    {
        foreach ((string id, string label) in Actions)
            if (id == actionId) return label;
        return actionId;
    }

    private void SetButtonLabel(string actionId, string text)
    {
        if (!rebindButtons.TryGetValue(actionId, out Button button) || button == null) return;
        Text label = button.GetComponentInChildren<Text>();
        if (label != null) label.text = text;
    }
}

