using UnityEngine;
using UnityEditor;

public class ResetVariableContext
{
    [InitializeOnLoadMethod]
    public static void Init()
    {
        // Register the callback for contextual menu
        EditorApplication.contextualPropertyMenu += OnPropertyContextMenu;
    }

    // Handles the property context menu
    static void OnPropertyContextMenu(GenericMenu menu, SerializedProperty property)
    {
        // Handling for Vector2
        if (property.propertyType == SerializedPropertyType.Vector2)
        {
            menu.AddItem(new GUIContent("Reset Vector To Zero"), false, () => ResetProperty(property, Vector2.zero));
            menu.AddItem(new GUIContent("Reset X Component To Zero"), false, () => ResetVector2Component(property, 0f, "x"));
            menu.AddItem(new GUIContent("Reset Y Component To Zero"), false, () => ResetVector2Component(property, 0f, "y"));
        }
        // Handling for Vector3
        else if (property.propertyType == SerializedPropertyType.Vector3)
        {
            menu.AddItem(new GUIContent("Reset Vector To Zero"), false, () => ResetProperty(property, Vector3.zero));
            menu.AddItem(new GUIContent("Reset X Component To Zero"), false, () => ResetVector3Component(property, 0f, "x"));
            menu.AddItem(new GUIContent("Reset Y Component To Zero"), false, () => ResetVector3Component(property, 0f, "y"));
            menu.AddItem(new GUIContent("Reset Z Component To Zero"), false, () => ResetVector3Component(property, 0f, "z"));
        }
        // Other types can be added here as necessary
        else if (property.propertyType == SerializedPropertyType.Float)
        {
            menu.AddItem(new GUIContent("Reset Value To Zero"), false, () => ResetProperty(property, 0f));
        }
        else if (property.propertyType == SerializedPropertyType.Integer)
        {
            menu.AddItem(new GUIContent("Reset Value To Zero"), false, () => ResetProperty(property, 0));
        }
        else if (property.propertyType == SerializedPropertyType.Boolean)
        {
            menu.AddItem(new GUIContent("Reset Value To False"), false, () => ResetProperty(property, false));
        }
        else if (property.propertyType == SerializedPropertyType.Color)
        {
            menu.AddItem(new GUIContent("Reset Value To Clear"), false, () => ResetProperty(property, Color.clear));
        }
        else if (property.propertyType == SerializedPropertyType.String)
        {
            menu.AddItem(new GUIContent("Reset Value To Empty"), false, () => ResetProperty(property, string.Empty));
        }
        // Additional property types can be added here
    }

    // Generic reset function for various property types
    static void ResetProperty(SerializedProperty property, object defaultValue)
    {
        switch (property.propertyType)
        {
            case SerializedPropertyType.Vector2:
                property.vector2Value = (Vector2)defaultValue;
                break;
            case SerializedPropertyType.Vector3:
                property.vector3Value = (Vector3)defaultValue;
                break;
            case SerializedPropertyType.Float:
                property.floatValue = (float)defaultValue;
                break;
            case SerializedPropertyType.Integer:
                property.intValue = (int)defaultValue;
                break;
            case SerializedPropertyType.Boolean:
                property.boolValue = (bool)defaultValue;
                break;
            case SerializedPropertyType.Color:
                property.colorValue = (Color)defaultValue;
                break;
            case SerializedPropertyType.String:
                property.stringValue = (string)defaultValue;
                break;
            // Additional types can be handled here
        }

        SerializeProp(property);
    }

    // Reset only the specified component of a Vector2 (X or Y)
    static void ResetVector2Component(SerializedProperty property, float value, string component)
    {
        Vector2 vector = property.vector2Value;

        switch (component.ToLower())
        {
            case "x":
                vector.x = value;
                break;
            case "y":
                vector.y = value;
                break;
            default:
                Debug.LogWarning("Invalid component specified for Vector2");
                return;
        }

        property.vector2Value = vector;
        SerializeProp(property);
    }

    // Reset only the specified component of a Vector3 (X, Y, or Z)
    static void ResetVector3Component(SerializedProperty property, float value, string component)
    {
        Vector3 vector = property.vector3Value;

        switch (component.ToLower())
        {
            case "x":
                vector.x = value;
                break;
            case "y":
                vector.y = value;
                break;
            case "z":
                vector.z = value;
                break;
            default:
                Debug.LogWarning("Invalid component specified for Vector3");
                return;
        }

        property.vector3Value = vector;
        SerializeProp(property);
    }

    // Apply the changes to the serialized property
    static void SerializeProp(SerializedProperty property)
    {
        property.serializedObject.ApplyModifiedProperties();
    }
}