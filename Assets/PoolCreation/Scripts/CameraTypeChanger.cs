using PoolCreator;
using UnityEngine;


public class CameraTypeChanger : MonoBehaviour
{
    public GameObject VuforiaARCamera;   // GameObject con VuforiaBehaviour + Camera (GameObject > Vuforia Engine > AR Camera)
    public GameObject GroundPlaneFinder; // GameObject con PlaneFinderBehaviour (GameObject > Vuforia Engine > Ground Plane > Plane Finder)
    public GameObject TopDownPlane;
    public Camera TopDownCamera;
    public PoolBuilderController buildController;

    void Start()
    {
        VuforiaARCamera.SetActive(false);
        GroundPlaneFinder.SetActive(false);
        TopDownPlane.SetActive(true);
        TopDownCamera.gameObject.SetActive(true);
        buildController.arCamera = TopDownCamera;
    }

     public void SwapToARMode()
    {
        GroundPlaneFinder.SetActive(true);
        VuforiaARCamera.SetActive(true);
        TopDownPlane.SetActive(false);
        TopDownCamera.gameObject.SetActive(false);

        buildController.arCamera = VuforiaARCamera.GetComponent<Camera>();

        buildController.FinishEditing();
    }

  
    public void SwapToTopDownMode()
    {
        buildController.BackToTopDownEditing();
        TopDownPlane.SetActive(true);
        GroundPlaneFinder.SetActive(false);
        VuforiaARCamera.SetActive(false);
        TopDownCamera.gameObject.SetActive(true);
        buildController.arCamera = TopDownCamera;
    }
}