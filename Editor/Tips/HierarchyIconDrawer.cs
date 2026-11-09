using UnityEditor;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

[InitializeOnLoad]
public static class HierarchyIconDrawer {
    
    // Loaded when first drawn: on a project's first open this class loads before the package's icon is imported.
    private static Texture2D requiredIcon;
    internal static Texture2D RequiredIcon => requiredIcon != null ? requiredIcon
        : requiredIcon = AssetDatabase.LoadAssetAtPath<Texture2D>("Packages/io.glitchr.toolkit/Editor/Tips/RequiredFieldIcon.png");
    private static readonly Dictionary<Type, FieldInfo[]> CachedFieldInfo = new();

    static HierarchyIconDrawer()
    {
#if UNITY_6000_5_OR_NEWER   // instance IDs became entity IDs; the old callback is an error from 6000.5
        EditorApplication.hierarchyWindowItemByEntityIdOnGUI += (id, rect) => Draw(EditorUtility.EntityIdToObject(id), rect);
#elif UNITY_6000_3_OR_NEWER // the callback still gives an int, InstanceIDToObject is obsolete
        EditorApplication.hierarchyWindowItemOnGUI += (id, rect) => Draw(EditorUtility.EntityIdToObject(id), rect);
#else
        EditorApplication.hierarchyWindowItemOnGUI += (id, rect) => Draw(EditorUtility.InstanceIDToObject(id), rect);
#endif
    }

    
    static void Draw(UnityEngine.Object item, Rect selectionRect) {
        if (item is not GameObject gameObject) return;

        // Use GetComponentsInChildren to include components on children
        foreach (var component in gameObject.GetComponents<Component>()) {
            if (component == null) continue;
            
            var fields = GetCachedFieldsWithRequiredAttribute(component.GetType());
            if (fields == null) continue;

            if (fields.Any(field => IsFieldUnassigned(field.GetValue(component)))) {
                var iconRect = new Rect(selectionRect.xMax - 20, selectionRect.y, 16, 16);
                GUI.Label(iconRect, new GUIContent(RequiredIcon, "One or more required fields are missing or empty."));
                break;
            }
        }
    }

    static FieldInfo[] GetCachedFieldsWithRequiredAttribute(Type componentType) {
        if (!CachedFieldInfo.TryGetValue(componentType, out FieldInfo[] fields)) {
            fields = componentType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            List<FieldInfo> requiredFields = new ();

            foreach (FieldInfo field in fields) {
                bool isSerialized = field.IsPublic || field.IsDefined(typeof(SerializeField), false);
                bool isRequired = field.IsDefined(typeof(RequiredFieldAttribute), false);

                if (isSerialized && isRequired) {
                    requiredFields.Add(field);
                }
            }
            
            fields = requiredFields.ToArray();
            CachedFieldInfo[componentType] = fields;
        }
        return fields;
    }

    static bool IsFieldUnassigned(object fieldValue) {
        if (fieldValue == null) return true;
        
        if (fieldValue is string stringValue && string.IsNullOrEmpty(stringValue)) return true;

        if (fieldValue is System.Collections.IEnumerable enumerable) {
            foreach (var item in enumerable) {
                if (item == null) return true;
            }
        }
        
        return false;
    }
}