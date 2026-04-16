using UnityEngine;
using UnityEngine.UI;
using Pointbreak.Core;

public class PointSizeController : MonoBehaviour
{
    [Header("References")]
    public Slider PointSizeSlider;
    public PointCloudRenderer TargetRenderer;

    [Header("Settings")]
    public float MinSize = 0.01f;
    public float MaxSize = 1f;

    private void Start()
    {
        if (PointSizeSlider != null)
        {
            PointSizeSlider.minValue = MinSize;
            PointSizeSlider.maxValue = MaxSize;

            if (TargetRenderer != null)
                PointSizeSlider.value = TargetRenderer.PointSize;

            // Add listener
            PointSizeSlider.onValueChanged.AddListener(OnSliderChanged);
        }
    }

    private void OnSliderChanged(float value)
    {
        if (TargetRenderer != null)
            TargetRenderer.PointSize = value;
    }

    private void OnDestroy()
    {
        if (PointSizeSlider != null)
            PointSizeSlider.onValueChanged.RemoveListener(OnSliderChanged);
    }
}