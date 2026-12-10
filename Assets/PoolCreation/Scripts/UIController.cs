using PoolCreator;
using UnityEngine;

public class UIController : MonoBehaviour
{
    public GameObject CreationButtons;
    public GameObject EditionButtons;
    public GameObject EditPool;
    public GameObject EditCorona;
    public PoolBuilderController stateController;

    enum Mode { Placing, Editing }
    enum SubMode { Pool, Corona }

    private SubMode _subMode = SubMode.Pool;
    private int _lastMode = -1;
    private SubMode _lastSubMode = (SubMode)(-1);

    private void Start()
    {
        CreationButtons.SetActive(true);
        EditionButtons.SetActive(false);
        EditPool.SetActive(false);
        EditCorona.SetActive(false);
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

    private void ApplyEditionSubMode()
    {
        bool editingCorona = _subMode == SubMode.Corona;
        if (EditPool != null) EditPool.SetActive(!editingCorona);
        if (EditCorona != null) EditCorona.SetActive(editingCorona);
    }
}