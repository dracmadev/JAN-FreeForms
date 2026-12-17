using PoolCreator;
using TMPro;
using UnityEngine;

public class UIController : MonoBehaviour
{
    public GameObject CreationButtons;
    public GameObject EditionButtons;
    public GameObject EditPool;
    public GameObject EditCorona;
    [Tooltip("Opcional: panel con los botones/sliders de la escalera de obra (añadir/quitar, posición, largada, peldaños...).")]
    public GameObject EditStairs;
    [Tooltip("Opcional: texto del botón que alterna entre la UI de piscina y la de escalera. Se cambia solo a \"Edit Stairs\" / \"Edit Pool\".")]
    public TMP_Text stairsToggleLabel;
    public PoolBuilderController stateController;

    enum Mode { Placing, Editing }
    enum SubMode { Pool, Corona, Stairs }

    private SubMode _subMode = SubMode.Pool;
    private int _lastMode = -1;
    private SubMode _lastSubMode = (SubMode)(-1);

    private void Start()
    {
        CreationButtons.SetActive(true);
        EditionButtons.SetActive(false);
        EditPool.SetActive(false);
        EditCorona.SetActive(false);
        if (EditStairs != null) EditStairs.SetActive(false);
    }

    private void Update()
    {
        if (stateController == null) return;

        int currentMode = stateController.GetMode();

       
        if (currentMode == _lastMode && _subMode == _lastSubMode) return;

        _lastMode = currentMode;
        _lastSubMode = _subMode;

        if (currentMode == (int)Mode.Placing)
        {
            _subMode = SubMode.Pool;
            _lastSubMode = SubMode.Pool;

            CreationButtons.SetActive(true);
            EditionButtons.SetActive(false);
            EditPool.SetActive(false);
            EditCorona.SetActive(false);
            if (EditStairs != null) EditStairs.SetActive(false);
            stateController.SetStairsEditing(false);
        }
        else if (currentMode == (int)Mode.Editing)
        {
            CreationButtons.SetActive(false);
            EditionButtons.SetActive(true);
            ApplyEditionSubMode();
        }
    }

    public void SwapToCoronaEdition()
    {
        _subMode = SubMode.Corona;
        if (stateController != null && stateController.GetMode() == (int)Mode.Editing)
        {
            _lastSubMode = _subMode;
            ApplyEditionSubMode();
        }
    }

    public void SwapToPoolEdition()
    {
        _subMode = SubMode.Pool;
        if (stateController != null && stateController.GetMode() == (int)Mode.Editing)
        {
            _lastSubMode = _subMode;
            ApplyEditionSubMode();
        }
    }

    /// <summary>Un único botón: alterna entre la UI de la escalera y la de la piscina.</summary>
    public void ToggleStairsEdition()
    {
        if (_subMode == SubMode.Stairs) SwapToPoolEdition();
        else SwapToStairsEdition();
    }

    public void SwapToStairsEdition()
    {
        _subMode = SubMode.Stairs;
        if (stateController != null && stateController.GetMode() == (int)Mode.Editing)
        {
            _lastSubMode = _subMode;
            ApplyEditionSubMode();
        }
    }

    private void ApplyEditionSubMode()
    {
        if (EditPool != null) EditPool.SetActive(_subMode == SubMode.Pool);
        if (EditCorona != null) EditCorona.SetActive(_subMode == SubMode.Corona);
        if (EditStairs != null) EditStairs.SetActive(_subMode == SubMode.Stairs);
        if (stairsToggleLabel != null) stairsToggleLabel.text = _subMode == SubMode.Stairs ? "Edit Pool" : "Edit Stairs";
        // Tiradores de inicio/fin de la escalera: solo visibles (y arrastrables) en el panel de escalera.
        if (stateController != null) stateController.SetStairsEditing(_subMode == SubMode.Stairs);
    }
}