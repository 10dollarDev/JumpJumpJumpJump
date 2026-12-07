using System;
using System.Linq;
using JumpJumpJumpJump.ChapterC;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
internal static class C2LocalSceneAudit
{
    static C2LocalSceneAudit() => EditorApplication.delayCall += Run;

    private static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        const string scenePath = "Assets/1.Scenes/Network/ChapterC/CC_S02_WolfPatrol.unity";
        var scene = EditorSceneManager.OpenPreviewScene(scenePath);
        try
        {
            var course = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<C2WolfChaseDirector>(true)).Single();
            var values = new SerializedObject(course);
            foreach (string name in new [] {"wolfA.sprite","wolfB.sprite","crumbleDeck","crumbleStone","crumbleTimer","stageCamera","bridgeCheckpointLamp","galleryCheckpointLamp","vista","dropGate","exitGate"})
                if (!values.FindProperty(name).objectReferenceValue) throw new InvalidOperationException("Unbound C2 field " + name);
            foreach (string name in new [] {"loftSurfaces","crumbleDust","tunnelLamps","galleryLamps"})
            {
                var array = values.FindProperty(name);
                for (int i=0;i<array.arraySize;i++)
                    if (!array.GetArrayElementAtIndex(i).objectReferenceValue) throw new InvalidOperationException("Unbound C2 field " + name);
            }
            int activeHazards = scene.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<JumpJumpJumpJump.Networking.StageOutcomeTrigger>(true)).Count();
            var body = course.GetComponent<Rigidbody2D>();
            Debug.Log($"[C2 source audit] Ready: spawn {body.position}, gravity {body.gravityScale}, hazards {activeHazards}, lofts {values.FindProperty("loftSurfaces").arraySize}");
        }
        catch (Exception e)
        {
            Debug.LogError("[C2 source audit] " + e);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}

