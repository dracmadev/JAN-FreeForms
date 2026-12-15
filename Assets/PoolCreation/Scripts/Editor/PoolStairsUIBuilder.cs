using System.Collections.Generic;
using PoolCreator;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Monta en la escena abierta la UI de la escalera de obra, reutilizando el estilo de los botones y
/// sliders que ya hay en el prefab Settings:
///  - Botón "Edit Stairs / Edit Pool" (dentro de Edition Buttons, debajo de "Edit Corona") que alterna
///    entre la UI de piscina y la de escalera (UIController.ToggleStairsEdition).
///  - Panel "Stairs Edition" en la columna derecha (la misma zona que usan los controles de redondez
///    y de material de corona, que en modo escalera están ocultos): añadir/quitar, centrar en el punto
///    seleccionado y sliders de largada, posición, peldaños, huella y tabica.
/// Se ejecuta sola UNA vez al compilar si la escena tiene un UIController sin panel de escalera, y
/// también desde el menú Pool Creator > Crear UI de escaleras (la rehace). Todo admite Ctrl+Z.
/// No guarda la escena: guárdala tú (Ctrl+S) cuando lo veas bien.
/// </summary>
[InitializeOnLoad]
static class PoolStairsUIBuilder
{
    const string PanelName = "Stairs Edition";
    const string ToggleName = "Stairs Toggle";
    const string AutoKey = "PoolStairsUIBuilder.AutoDone";

    // Columna derecha, en unidades del Canvas (resolución de referencia 800x400, origen en el centro).
    const float ColX = 300f;

    static PoolStairsUIBuilder()
    {
        EditorApplication.delayCall += AutoBuild;
    }

    static void AutoBuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (SessionState.GetBool(AutoKey, false)) return;
        var ui = Object.FindFirstObjectByType<UIController>(FindObjectsInactive.Include);
        if (ui == null || ui.EditStairs != null) return;
        SessionState.SetBool(AutoKey, true);
        Build(ui);
    }

    [MenuItem("Pool Creator/Crear UI de escaleras")]
    static void BuildFromMenu()
    {
        var ui = Object.FindFirstObjectByType<UIController>(FindObjectsInactive.Include);
        if (ui == null)
        {
            EditorUtility.DisplayDialog("Pool Creator", "No hay ningún UIController en la escena abierta.", "OK");
            return;
        }
        Build(ui);
    }

    static void Build(UIController ui)
    {
        var controller = ui.stateController != null
            ? ui.stateController
            : Object.FindFirstObjectByType<PoolBuilderController>(FindObjectsInactive.Include);
        if (controller == null) { Debug.LogWarning("PoolStairsUIBuilder: no encuentro el PoolBuilderController."); return; }

        Transform root = ui.transform;
        Transform edition = root.Find("Edition Buttons");
        Transform buttonTemplate = root.Find("Edition Buttons/Pool Edition/Button");          // "Edit Corona"
        Transform sliderTemplate = root.Find("Edition Buttons/Pool Edition/SetRoundness");
        if (edition == null || buttonTemplate == null || sliderTemplate == null)
        {
            Debug.LogWarning("PoolStairsUIBuilder: no encuentro 'Edition Buttons', su botón 'Edit Corona' o el slider 'SetRoundness' dentro del UIController. No se ha creado nada.");
            return;
        }

        Undo.SetCurrentGroupName("Crear UI de escaleras");
        int group = Undo.GetCurrentGroup();

        // Rehacer desde cero si ya existía.
        foreach (var old in new[] { edition.Find(PanelName), edition.Find(ToggleName) })
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        // Fila provisional "Stairs Buttons" (botones sin función, arriba del todo, pisaba "Reset"): se desactiva, no se borra.
        var draft = root.Find("Stairs Buttons");
        if (draft != null && draft.gameObject.activeSelf)
        {
            Undo.RecordObject(draft.gameObject, "Ocultar Stairs Buttons");
            draft.gameObject.SetActive(false);
        }

        // ---- Botón que alterna piscina <-> escalera (visible en todo el modo edición) ----
        var toggle = CloneButton(buttonTemplate, edition, ToggleName, "Edit Stairs", new Vector2(-289.375f, 30f));
        UnityEventTools.AddPersistentListener(toggle.onClick, ui.ToggleStairsEdition);

        // ---- Panel de escalera ----
        var panelGo = new GameObject(PanelName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(panelGo, "Crear panel escalera");
        panelGo.layer = edition.gameObject.layer;
        var panel = (RectTransform)panelGo.transform;
        panel.SetParent(edition, false);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = Vector2.zero;
        panel.sizeDelta = new Vector2(100f, 100f);

        var add = CloneButton(buttonTemplate, panel, "AddRemoveStairs", "Add / Remove stairs", new Vector2(ColX, 150f));
        UnityEventTools.AddPersistentListener(add.onClick, controller.ToggleStairs);

        var center = CloneButton(buttonTemplate, panel, "CenterOnPoint", "Stairs at selected point", new Vector2(ColX, 112f));
        UnityEventTools.AddPersistentListener(center.onClick, controller.CenterStairsOnSelectedPoint);

        var labelStyle = buttonTemplate.GetComponentInChildren<TMP_Text>(true);

        var length = CloneSlider(sliderTemplate, panel, labelStyle, "StairsLength", "Length (m)", 70f, 0.3f, 6f, 1.5f, false);
        UnityEventTools.AddPersistentListener(length.onValueChanged, controller.SetStairsLength);

        var position = CloneSlider(sliderTemplate, panel, labelStyle, "StairsPosition", "Position", 36f, 0f, 1f, 0f, false);
        UnityEventTools.AddPersistentListener(position.onValueChanged, controller.SetStairsPosition);

        var steps = CloneSlider(sliderTemplate, panel, labelStyle, "StairsSteps", "Steps", 2f, 1f, 8f, 4f, true);
        UnityEventTools.AddPersistentListener(steps.onValueChanged, controller.SetStairsStepCount);

        var tread = CloneSlider(sliderTemplate, panel, labelStyle, "StairsTread", "Tread depth (m)", -32f, 0.25f, 0.6f, 0.35f, false);
        UnityEventTools.AddPersistentListener(tread.onValueChanged, controller.SetStairsTreadDepth);

        var riser = CloneSlider(sliderTemplate, panel, labelStyle, "StairsRiser", "Step height (m)", -66f, 0.15f, 0.35f, 0.25f, false);
        UnityEventTools.AddPersistentListener(riser.onValueChanged, controller.SetStairsRiserHeight);

        panelGo.SetActive(false); // lo muestra UIController al pasar a modo escalera

        // ---- Referencias en UIController ----
        Undo.RecordObject(ui, "Asignar panel escalera");
        ui.EditStairs = panelGo;
        ui.stairsToggleLabel = toggle.GetComponentInChildren<TMP_Text>(true);
        PrefabUtility.RecordPrefabInstancePropertyModifications(ui);

        // ---- Eventos del controlador -> sliders (posición y largada máxima se actualizan solos) ----
        Undo.RecordObject(controller, "Conectar eventos escalera");
        RemoveCallsTo(controller.onStairsPositionChanged, position);
        RemoveCallsTo(controller.onStairsMaxLengthChanged, length);
        UnityEventTools.AddPersistentListener(controller.onStairsPositionChanged, position.SetValueWithoutNotify);
        var setMax = (UnityAction<float>)System.Delegate.CreateDelegate(typeof(UnityAction<float>), length, "set_maxValue");
        UnityEventTools.AddPersistentListener(controller.onStairsMaxLengthChanged, setMax);
        PrefabUtility.RecordPrefabInstancePropertyModifications(controller);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
        Selection.activeGameObject = panelGo;
        Debug.Log("PoolStairsUIBuilder: UI de escaleras creada en " + ui.gameObject.scene.name + ". Guarda la escena (Ctrl+S) para conservarla.");
    }

    static Button CloneButton(Transform template, Transform parent, string name, string text, Vector2 pos)
    {
        var go = Object.Instantiate(template.gameObject, parent, false);
        Undo.RegisterCreatedObjectUndo(go, "Crear botón");
        go.name = name;
        go.SetActive(true);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(160f, 30f);
        var b = go.GetComponent<Button>();
        ClearPersistent(b.onClick);
        var label = go.GetComponentInChildren<TMP_Text>(true);
        if (label != null) label.text = text;
        return b;
    }

    static Slider CloneSlider(Transform template, Transform parent, TMP_Text labelStyle, string name, string caption,
                              float y, float min, float max, float value, bool whole)
    {
        var go = Object.Instantiate(template.gameObject, parent, false);
        Undo.RegisterCreatedObjectUndo(go, "Crear slider");
        go.name = name;
        go.SetActive(true);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(ColX, y - 8f);
        rt.sizeDelta = new Vector2(160f, 20f);
        var s = go.GetComponent<Slider>();
        ClearPersistent(s.onValueChanged);
        s.wholeNumbers = whole;
        s.minValue = min;
        s.maxValue = max;
        s.SetValueWithoutNotify(value);

        // Etiqueta encima del slider.
        var lgo = new GameObject(name + " Label", typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(lgo, "Crear etiqueta");
        lgo.layer = parent.gameObject.layer;
        var lrt = (RectTransform)lgo.transform;
        lrt.SetParent(parent, false);
        lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
        lrt.anchoredPosition = new Vector2(ColX, y + 8f);
        lrt.sizeDelta = new Vector2(160f, 16f);
        var t = lgo.AddComponent<TextMeshProUGUI>();
        if (labelStyle != null)
        {
            t.font = labelStyle.font;
            t.fontSharedMaterial = labelStyle.fontSharedMaterial;
            t.color = labelStyle.color;
        }
        t.fontSize = 12f;
        t.enableAutoSizing = false;
        t.alignment = TextAlignmentOptions.Left;
        t.raycastTarget = false;
        t.text = caption;
        return s;
    }

    static void ClearPersistent(UnityEventBase evt)
    {
        for (int i = evt.GetPersistentEventCount() - 1; i >= 0; i--)
            UnityEventTools.RemovePersistentListener(evt, i);
    }

    static void RemoveCallsTo(UnityEventBase evt, Object target)
    {
        for (int i = evt.GetPersistentEventCount() - 1; i >= 0; i--)
        {
            var tgt = evt.GetPersistentTarget(i);
            if (tgt == null || tgt == target) UnityEventTools.RemovePersistentListener(evt, i);
        }
    }
}
