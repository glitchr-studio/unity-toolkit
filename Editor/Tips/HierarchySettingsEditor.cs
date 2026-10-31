using UnityEditor;
using UnityEngine;

public class HierarchySettingsEditor : EditorWindow
{
    private bool _reloadSceneEnabled = true;
    private bool _domainReloadEnabled = true;

    [MenuItem("Tools/Hierarchy Settings")]
    public static void ShowWindow()
    {
        GetWindow<HierarchySettingsEditor>("Hierarchy Settings");
    }

    private void OnEnable()
    {
        // Load current settings
        if (EditorSettings.enterPlayModeOptionsEnabled)
        {
            var options = EditorSettings.enterPlayModeOptions;
            _reloadSceneEnabled = (options & EnterPlayModeOptions.DisableSceneReload) == 0;
            _domainReloadEnabled = (options & EnterPlayModeOptions.DisableDomainReload) == 0;
        }
        else
        {
            _reloadSceneEnabled = true;
            _domainReloadEnabled = true;
        }
    }

    private void OnGUI()
    {
        GUILayout.Label("Enter Play Mode Options", EditorStyles.boldLabel);

        // Reload Scene Option
        bool newReloadSceneEnabled = EditorGUILayout.Toggle("Reload Scene", _reloadSceneEnabled);
        if (newReloadSceneEnabled != _reloadSceneEnabled)
        {
            _reloadSceneEnabled = newReloadSceneEnabled;
            UpdateSettings();
        }

        // Domain Reload Option
        bool newDomainReloadEnabled = EditorGUILayout.Toggle("Domain Reload", _domainReloadEnabled);
        if (newDomainReloadEnabled != _domainReloadEnabled)
        {
            _domainReloadEnabled = newDomainReloadEnabled;
            UpdateSettings();
        }

        if (GUILayout.Button("Reset to Defaults"))
        {
            ResetToDefaults();
        }
    }

    private void UpdateSettings()
    {
        EditorSettings.enterPlayModeOptionsEnabled = true; // Always enable Enter Play Mode Options

        EnterPlayModeOptions options = EnterPlayModeOptions.None;

        if (!_reloadSceneEnabled)
        {
            options |= EnterPlayModeOptions.DisableSceneReload;
        }
        if (!_domainReloadEnabled)
        {
            options |= EnterPlayModeOptions.DisableDomainReload;
        }

        EditorSettings.enterPlayModeOptions = options;

        Debug.Log("Enter Play Mode Options updated!");
    }

    private void ResetToDefaults()
    {
        // Reset Editor Settings
        EditorSettings.enterPlayModeOptionsEnabled = false;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.None;

        // Reset UI
        _reloadSceneEnabled = true;
        _domainReloadEnabled = true;

        Debug.Log("Enter Play Mode Options reset to defaults!");
    }
}