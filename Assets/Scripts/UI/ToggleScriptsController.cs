using UnityEngine;
using TMPro; // Required for TextMeshPro components

public class ToggleScriptsController : MonoBehaviour
{
    [Header("Target Elements")]
    [Tooltip("The GameObject you want to enable/disable.")]
    public MonoBehaviour targetObject;

    [Tooltip("The TextMeshPro text component to update.")]
    public TMP_Text buttonText;

    [Header("Customizable Text Values")]
    [Tooltip("Text to show when the target object is currently ENABLED (e.g., 'Close Menu').")]
    public string textWhenEnabled = "Disable Object";

    [Tooltip("Text to show when the target object is currently DISABLED (e.g., 'Open Menu').")]
    public string textWhenDisabled = "Enable Object";

    private void Start()
    {
        // Ensure the text matches the object's initial state when the game starts
        UpdateTextUI();
    }

    // Call this method from your UI Button's OnClick() event
    public void ToggleTargetObject()
    {
        if (targetObject != null)
        {
            // Toggle the active state of the target object
            bool currentState = targetObject.enabled;
            targetObject.enabled = !currentState;

            // Update the text based on the new state
            UpdateTextUI();
        }
        else
        {
            Debug.LogWarning("ToggleController: Target Object is missing. Please assign it in the Inspector.");
        }
    }

    private void UpdateTextUI()
    {
        if (buttonText != null && targetObject != null)
        {
            // Set the text to match whether the object is currently enabled or not
            buttonText.text = targetObject.enabled ? textWhenEnabled : textWhenDisabled;
        }
    }
}