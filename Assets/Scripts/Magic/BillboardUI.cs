using UnityEngine;

public class BillboardUI : MonoBehaviour
{
    private static Transform cachedCamTransform;

    private void OnEnable()
    {
        EnsureCamera();
        AlignWithCamera();
    }

    private void Start()
    {
        EnsureCamera();
    }

    private void LateUpdate()
    {
        AlignWithCamera();
    }

    private static void EnsureCamera()
    {
        if (cachedCamTransform == null && Camera.main != null)
        {
            cachedCamTransform = Camera.main.transform;
        }
    }

    private void AlignWithCamera()
    {
        if (cachedCamTransform == null)
        {
            EnsureCamera();
            if (cachedCamTransform == null) return;
        }

        transform.rotation = Quaternion.LookRotation(cachedCamTransform.forward, cachedCamTransform.up);
    }
}
