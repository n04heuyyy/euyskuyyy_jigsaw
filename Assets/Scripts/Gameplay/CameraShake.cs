using System.Collections;
using UnityEngine;

public class CameraShake : MonoBehaviour
{
    public static CameraShake Instance { get; private set; }
    private Vector3 originalPos;
    private Coroutine shakeCoroutine;
    private Camera mainCam;
    private float defaultOrthoSize;
    private Coroutine zoomCoroutine;

    void Awake()
    {
        if (Instance == null) Instance = this;
        originalPos = transform.localPosition;
        mainCam = GetComponent<Camera>();
        if (mainCam != null) defaultOrthoSize = mainCam.orthographicSize;
    }

    public void TriggerShake(float duration = 0.08f, float magnitude = 0.06f)
    {
        if (shakeCoroutine != null) StopCoroutine(shakeCoroutine);
        shakeCoroutine = StartCoroutine(ShakeRoutine(duration, magnitude));
    }

    private IEnumerator ShakeRoutine(float duration, float magnitude)
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            float x = Random.Range(-1f, 1f) * magnitude;
            float y = Random.Range(-1f, 1f) * magnitude;

            transform.localPosition = new Vector3(originalPos.x + x, originalPos.y + y, originalPos.z);
            elapsed += Time.unscaledDeltaTime; // Tetap mulus meski timeScale berubah
            yield return null;
        }

        transform.localPosition = originalPos;
    }

    public void TriggerVictoryZoom(Vector3 focusWorldPos, float targetZoomSize = 3.8f, float duration = 0.9f)
    {
        if (mainCam == null) return;
        if (zoomCoroutine != null) StopCoroutine(zoomCoroutine);
        zoomCoroutine = StartCoroutine(VictoryZoomRoutine(focusWorldPos, targetZoomSize, duration));
    }

    private IEnumerator VictoryZoomRoutine(Vector3 focusPos, float targetSize, float duration)
    {
        Vector3 startPos = originalPos;
        Vector3 targetPos = new Vector3(focusPos.x, focusPos.y, originalPos.z);
        float startSize = mainCam.orthographicSize;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            transform.localPosition = Vector3.Lerp(startPos, targetPos, t);
            mainCam.orthographicSize = Mathf.Lerp(startSize, targetSize, t);
            yield return null;
        }

        originalPos = targetPos; // Sinkronkan agar shake tidak menarik kamera balik
    }
}