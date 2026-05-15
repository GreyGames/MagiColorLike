using UnityEngine;
using UnityEngine.EventSystems;

public class SimpleRotator : MonoBehaviour
{
    [SerializeField] private float degreesPerSecond = 15f;
    [SerializeField] private bool autoRotateWhenIdle = false;
    [SerializeField] private float dragDegreesPerPixel = 0.2f;
    [SerializeField] private bool invertDrag = false;
    [SerializeField] private bool ignoreDragWhenPointerOverUi = true;
    [SerializeField] private Transform target;

    private bool isDragging;
    private Vector2 lastPointerPosition;

    private void Update()
    {
        Transform rotateTarget = target != null ? target : transform;

        if (TryGetHorizontalDragDelta(out float horizontalDeltaPixels))
        {
            float direction = invertDrag ? -1f : 1f;
            float deltaDegrees = horizontalDeltaPixels * dragDegreesPerPixel * direction;
            rotateTarget.Rotate(0f, deltaDegrees, 0f, Space.World);
            return;
        }

        if (autoRotateWhenIdle)
        {
            rotateTarget.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World);
        }
    }

    private bool TryGetHorizontalDragDelta(out float horizontalDeltaPixels)
    {
        horizontalDeltaPixels = 0f;

        if (Input.touchCount > 0)
        {
            Touch touch = Input.GetTouch(0);
            switch (touch.phase)
            {
                case TouchPhase.Began:
                    if (ignoreDragWhenPointerOverUi && IsPointerOverUi(touch.fingerId))
                    {
                        isDragging = false;
                        return false;
                    }

                    isDragging = true;
                    lastPointerPosition = touch.position;
                    return false;

                case TouchPhase.Moved:
                    if (!isDragging)
                    {
                        return false;
                    }

                    horizontalDeltaPixels = touch.position.x - lastPointerPosition.x;
                    lastPointerPosition = touch.position;
                    return Mathf.Abs(horizontalDeltaPixels) > Mathf.Epsilon;

                case TouchPhase.Ended:
                case TouchPhase.Canceled:
                    isDragging = false;
                    return false;
            }

            return false;
        }

        if (Input.GetMouseButtonDown(0))
        {
            if (ignoreDragWhenPointerOverUi && IsPointerOverUi(-1))
            {
                isDragging = false;
                return false;
            }

            isDragging = true;
            lastPointerPosition = Input.mousePosition;
            return false;
        }

        if (Input.GetMouseButton(0) && isDragging)
        {
            Vector2 currentMousePosition = Input.mousePosition;
            horizontalDeltaPixels = currentMousePosition.x - lastPointerPosition.x;
            lastPointerPosition = currentMousePosition;
            return Mathf.Abs(horizontalDeltaPixels) > Mathf.Epsilon;
        }

        if (Input.GetMouseButtonUp(0))
        {
            isDragging = false;
        }

        return false;
    }

    private static bool IsPointerOverUi(int pointerId)
    {
        if (EventSystem.current == null)
        {
            return false;
        }

        return pointerId >= 0
            ? EventSystem.current.IsPointerOverGameObject(pointerId)
            : EventSystem.current.IsPointerOverGameObject();
    }
}
