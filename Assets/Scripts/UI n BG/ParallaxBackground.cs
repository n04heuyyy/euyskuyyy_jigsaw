using UnityEngine;
using UnityEngine.InputSystem;

public class ParallaxBackground : MonoBehaviour
{
    [SerializeField] private float moveStrength = 0.15f;
    [SerializeField] private float smoothSpeed = 4f;

    private Vector3 startPos;

    void Start()
    {
        startPos = transform.position;
    }

    void Update()
    {
        if (Mouse.current == null) return;

        Vector2 mousePos = Mouse.current.position.ReadValue();
        // Normalisasi posisi kursor ke rentang -0.5 s.d. 0.5
        float normX = (mousePos.x / Screen.width) - 0.5f;
        float normY = (mousePos.y / Screen.height) - 0.5f;

        Vector3 targetPos = startPos + new Vector3(-normX * moveStrength, -normY * moveStrength, 0f);
        transform.position = Vector3.Lerp(transform.position, targetPos, Time.unscaledDeltaTime * smoothSpeed);
    }
}