using UnityEngine;
using UnityEditor;

[InitializeOnLoad]
public class DropHandler
{
    static DropHandler()
    {
#if UNITY_6000_3_OR_NEWER   // instance IDs became entity IDs: the int handler is obsolete in 6000.3, an error from 6000.5
        DragAndDrop.AddDropHandlerV2((EntityId dropTarget, HierarchyDropFlags dropMode, Transform parent, bool perform) => OnDropHandler(perform));
#else
        DragAndDrop.AddDropHandler((int dropTarget, HierarchyDropFlags dropMode, Transform parent, bool perform) => OnDropHandler(perform));
#endif
    }

    static DragAndDropVisualMode OnDropHandler(bool perform)
    {
        MonoScript script = GetScript();
        if (script != null)
        {
            if (perform)
            {
                GameObject go = CreateObj(script.name);
                           go.AddComponent(script.GetClass());
            }
            return DragAndDropVisualMode.Copy;
        }
        return DragAndDropVisualMode.None;
    }

    static MonoScript GetScript()
    {
        foreach(Object dragged in DragAndDrop.objectReferences)
        {
            if (dragged is MonoScript ms) {
                return ms;
            }
        }
        return null;
    }

    private static GameObject CreateObj(string name)
    {
        GameObject go = new GameObject(name);

        if (Selection.activeGameObject)
        {
            go.transform.parent = Selection.activeGameObject.transform;
        }
        
        Selection.activeObject = go;
        return go;
    }
}