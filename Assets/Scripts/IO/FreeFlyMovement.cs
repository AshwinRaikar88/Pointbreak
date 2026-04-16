using UnityEngine;
using UnityEngine.InputSystem;

public class FreeFlyMovement : MonoBehaviour
{
    [Header("Movement Settings")]
    public float MoveSpeed = 5f;          // Base speed
    public float BoostMultiplier = 2f;    // Speed when holding shift

    private void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        // Base movement speed per frame
        float speed = MoveSpeed * Time.deltaTime;
        if (kb.leftShiftKey.isPressed) speed *= BoostMultiplier;

        Vector3 move = Vector3.zero;

        // Horizontal/forward-back
        if (kb.wKey.isPressed) move += transform.forward;
        if (kb.sKey.isPressed) move -= transform.forward;
        if (kb.aKey.isPressed) move -= transform.right;
        if (kb.dKey.isPressed) move += transform.right;

        // Vertical
        if (kb.qKey.isPressed) move -= transform.up;
        if (kb.eKey.isPressed) move += transform.up;

        transform.position += move * speed;
    }
}