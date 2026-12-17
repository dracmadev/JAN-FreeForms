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
///  - Panel "Stairs Edition". Columna izquierda: presets (Straight / Corner / Whole side), estilo de
///    esquina (desplegable). Columna derecha: añadir/quitar, centrar en el punto
///    seleccionado y sliders de largada, posición, peldaños, huella y tabica. Son las zonas que usan
///    los controles de piscina y de corona, que en modo escalera están ocultos.
///  - Inicio y fin se arrastran en la escena con dos bolas (las crea PoolBuilderController).
/// Se ejecuta sola UNA vez al compilar si la escena tiene un UIController sin panel de escalera (o con
/// el panel de una versión anterior, sin desplegable de esquina), y
/// también desde el menú Pool Creator > Crear UI de escaleras (la rehace). Todo admite Ctrl+Z.
/// No guarda la escena: guárdala tú (Ctrl+S) cuando lo veas bien.
/// </summary>
[InitializeOnLoad]
static class PoolStairsUIBuilder
{
    const string PanelName = "Stairs Edition";
    const string ToggleName = "Stairs Toggle";
    const string AutoKey = "PoolStairsUIBuilder.AutoDone.v8";

    // Columna derecha, en unidades del Canvas (resolución de referencia 800x400, origen en el centro).
    const float ColX = 300f;
    const float LeftX = -289.375f;
    const string VersionMarker = "StairsCornerStyle v8"; // si el panel no lo tiene, es de una versión anterior

    static PoolStairsUIBuilder()
    {
        EditorApplication.delayCall += AutoBuild;
        // Si se recompila durante Play, se monta al volver al modo edición.
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoBuild; };
    }

    static void AutoBuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (SessionState.GetBool(AutoKey, false)) return;
        var ui = Object.FindFirstObjectByType<UIController>(FindObjectsInactive.Include);
        if (ui == null) return;
        if (ui.EditStairs != null && ui.EditStairs.transform.Find(VersionMarker) != null) return;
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
        Transform dropdownTemplate = root.Find("Edition Buttons/CoronaEdition/CoronaMaterials");
        if (edition == null || buttonTemplate == null || sliderTemplate == null || dropdownTemplate == null)
        {
            Debug.LogWarning("PoolStairsUIBuilder: no encuentro 'Edition Buttons', su botón 'Edit Corona', el slider 'SetRoundness' o el desplegable 'CoronaMaterials' dentro del UIController. No se ha creado nada.");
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
        var toggle = CloneButton(buttonTemplate, edition, ToggleName, "Edit Stairs", new Vector2(LeftX, 113f));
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

        var add = CloneButton(buttonTemplate, panel, "AddRemoveStairs", "Add / Remove stairs", new Vector2(ColX, 150f), 30f);
        UnityEventTools.AddPersistentListener(add.onClick, controller.ToggleStairs);

        var center = CloneButton(buttonTemplate, panel, "CenterOnPoint", "Stairs at selected point", new Vector2(ColX, 115f), 30f);
        UnityEventTools.AddPersistentListener(center.onClick, controller.CenterStairsOnSelectedPoint);

        var labelStyle = buttonTemplate.GetComponentInChildren<TMP_Text>(true);

        // Columna izquierda: presets + esquinas.
        // Pegadas a la pared:
        var pStraight = CloneButton(buttonTemplate, panel, "PresetStraight", "Straight (one side)", new Vector2(LeftX, 76f), 24f);
        UnityEventTools.AddPersistentListener(pStraight.onClick, controller.StairsPresetStraight);
        var pCorner = CloneButton(buttonTemplate, panel, "PresetCorner", "Corner (2 sides)", new Vector2(LeftX, 50f), 24f);
        UnityEventTools.AddPersistentListener(pCorner.onClick, controller.StairsPresetCorner);
        var pSide = CloneButton(buttonTemplate, panel, "PresetWholeSide", "Whole side", new Vector2(LeftX, 24f), 24f);
        UnityEventTools.AddPersistentListener(pSide.onClick, controller.StairsPresetWholeSide);
        // Curva libre (el último peldaño es una curva editable con dos puntos de control):
        var pDiag = CloneButton(buttonTemplate, panel, "PresetDiagonal", "Diagonal (curve)", new Vector2(LeftX, -2f), 24f);
        UnityEventTools.AddPersistentListener(pDiag.onClick, controller.StairsPresetDiagonal);
        var pArc = CloneButton(buttonTemplate, panel, "PresetArc", "Semicircle (curve)", new Vector2(LeftX, -28f), 24f);
        UnityEventTools.AddPersistentListener(pArc.onClick, controller.StairsPresetArc);

        var style = CloneDropdown(dropdownTemplate, panel, labelStyle, VersionMarker, "Corner style", new Vector2(LeftX, -60f),
                                  new[] { "Straight corner", "Rounded corner", "Diagonal corner" }, 1);
        UnityEventTools.AddPersistentListener(style.onValueChanged, controller.SetStairsCornerStyle);


        // Columna derecha: añadir/quitar, centrar y perfil.

        var length = CloneSlider(sliderTemplate, panel, labelStyle, "StairsLength", "Length (m)", 78f, 0.3f, 6f, 1.5f, false);
        UnityEventTools.AddPersistentListener(length.onValueChanged, controller.SetStairsLength);

        var position = CloneSlider(sliderTemplate, panel, labelStyle, "StairsPosition", "Position", 44f, 0f, 1f, 0f, false);
        UnityEventTools.AddPersistentListener(position.onValueChanged, controller.SetStairsPosition);

        var steps = CloneSlider(sliderTemplate, panel, labelStyle, "StairsSteps", "Steps", 10f, 1f, 12f, 4f, true);
        UnityEventTools.AddPersistentListener(steps.onValueChanged, controller.SetStairsStepCount);

        // La altura de peldaño ya no se elige: sale de la profundidad / (peldaños + 1). Se muestra aquí
        // (en naranja si no es cómoda) junto a un botón Auto que elige los peldaños para ~18 cm.
        var riserText = AddLabel(panel, labelStyle, "StairsRiserInfo", "Height: -", new Vector2(ColX - 30f, -22f));
        ((RectTransform)riserText.transform).sizeDelta = new Vector2(100f, 20f);
        riserText.fontSize = 13f;
        riserText.richText = true;
        riserText.textWrappingMode = TextWrappingModes.NoWrap;
        var auto = CloneButton(buttonTemplate, panel, "StairsAutoSteps", "Auto", new Vector2(ColX + 50f, -22f), 22f, 60f);
        UnityEventTools.AddPersistentListener(auto.onClick, controller.StairsAutoSteps);

        var tread = CloneSlider(sliderTemplate, panel, labelStyle, "StairsTread", "Tread depth (m)", -56f, 0.25f, 0.6f, 0.35f, false);
        UnityEventTools.AddPersistentListener(tread.onValueChanged, controller.SetStairsTreadDepth);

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
        RemoveCallsTo(controller.onStairsLengthChanged, length);
        RemoveCallsTo(controller.onStairsCornerStyleChanged, style);
        RemoveCallsTo(controller.onStairsStepCountChanged, steps);
        RemoveCallsTo(controller.onStairsRiserTextChanged, riserText);
        UnityEventTools.AddPersistentListener(controller.onStairsStepCountChanged, steps.SetValueWithoutNotify);
        var setText = (UnityAction<string>)System.Delegate.CreateDelegate(typeof(UnityAction<string>), riserText, "set_text");
        UnityEventTools.AddPersistentListener(controller.onStairsRiserTextChanged, setText);
        UnityEventTools.AddPersistentListener(controller.onStairsLengthChanged, length.SetValueWithoutNotify);
        UnityEventTools.AddPersistentListener(controller.onStairsCornerStyleChanged, style.SetValueWithoutNotify);
        UnityEventTools.AddPersistentListener(controller.onStairsPositionChanged, position.SetValueWithoutNotify);
        var setMax = (UnityAction<float>)System.Delegate.CreateDelegate(typeof(UnityAction<float>), length, "set_maxValue");
        UnityEventTools.AddPersistentListener(controller.onStairsMaxLengthChanged, setMax);
        PrefabUtility.RecordPrefabInstancePropertyModifications(controller);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
        Selection.activeGameObject = panelGo;
        Debug.Log("PoolStairsUIBuilder: UI de escaleras creada en " + ui.gameObject.scene.name + ". Guarda la escena (Ctrl+S) para conservarla.");
    }

    static Button CloneButton(Transform template, Transform parent, string name, string text, Vector2 pos, float height = 30f, float width = 160f)
    {
        var go = Object.Instantiate(template.gameObject, parent, false);
        Undo.RegisterCreatedObjectUndo(go, "Crear botón");
        go.name = name;
        go.SetActive(true);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(width, height);
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
        var b = go.GetComponent<Button>();
        ClearPersistent(b.onClick);
        var label = go.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.text = text;
            // Sin saltos de línea y con autoajuste: el texto se encoge para caber en una línea (antes partía en dos).
            float max = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
            label.enableAutoSizing = true;
            label.fontSizeMin = 8f;
            label.fontSizeMax = max;
            label.textWrappingMode = TextWrappingModes.NoWrap;
        }
        return b;
    }

    static Slider CloneSlider(Transform template, Transform parent, TMP_Text labelStyle, string name, string caption,
                              float y, float min, float max, float value, bool whole, float x = ColX)
    {
        var go = Object.Instantiate(template.gameObject, parent, false);
        Undo.RegisterCreatedObjectUndo(go, "Crear slider");
        go.name = name;
        go.SetActive(true);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y - 8f);
        rt.sizeDelta = new Vector2(160f, 20f);
        // SetRoundness es un slider horizontal girado -90º (vertical); aquí lo queremos horizontal.
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
        var s = go.GetComponent<Slider>();
        s.direction = Slider.Direction.LeftToRight;
        ClearPersistent(s.onValueChanged);
        s.wholeNumbers = whole;
        s.minValue = min;
        s.maxValue = max;
        s.SetValueWithoutNotify(value);

        AddLabel(parent, labelStyle, name + " Label", caption, new Vector2(x, y + 8f));
        return s;
    }

    static TMP_Dropdown CloneDropdown(Transform template, Transform parent, TMP_Text labelStyle, string name, string caption,
                                      Vector2 pos, string[] options, int value)
    {
        var go = Object.Instantiate(template.gameObject, parent, false);
        Undo.RegisterCreatedObjectUndo(go, "Crear desplegable");
        go.name = name;
        go.SetActive(true);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(pos.x, pos.y - 10f);
        rt.sizeDelta = new Vector2(160f, 30f);
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
        var dd = go.GetComponent<TMP_Dropdown>();
        ClearPersistent(dd.onValueChanged);
        dd.ClearOptions();
        dd.AddOptions(new List<string>(options));
        dd.SetValueWithoutNotify(value);
        dd.RefreshShownValue();
        AddLabel(parent, labelStyle, name + " Label", caption, new Vector2(pos.x, pos.y + 13f));
        return dd;
    }

    static TMP_Text AddLabel(Transform parent, TMP_Text labelStyle, string name, string caption, Vector2 pos)
    {
        var lgo = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(lgo, "Crear etiqueta");
        lgo.layer = parent.gameObject.layer;
        var lrt = (RectTransform)lgo.transform;
        lrt.SetParent(parent, false);
        lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
        lrt.anchoredPosition = pos;
        lrt.sizeDelta = new Vector2(160f, 16f);
        var t = lgo.AddComponent<TextMeshProUGUI>();
        if (labelStyle != null)
        {
            t.font = labelStyle.font;
            t.fontSharedMaterial = labelStyle.fontSharedMaterial;
        }
        t.color = Color.white;
        t.fontSize = 12f;
        t.enableAutoSizing = false;
        t.alignment = TextAlignmentOptions.Left;
        t.raycastTarget = false;
        t.text = caption;
        return t;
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
