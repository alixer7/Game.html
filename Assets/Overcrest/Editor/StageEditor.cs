using System;
using Overcrest.Core;
using UnityEditor;
using UnityEngine;

namespace Overcrest.EditorTools
{
    /// <summary>Lets you choose the track that the scene shows while the game is not running.</summary>
    [CustomEditor(typeof(Stage))]
    internal sealed class StageEditor : Editor
    {
        private string[] _ids, _names;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_camera"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_sun"));

            SerializedProperty track = serializedObject.FindProperty("_previewTrack");
            int current = Mathf.Max(0, Array.IndexOf(_ids, track.stringValue));
            int chosen = EditorGUILayout.Popup("Track on show", current, _names);
            if (_ids[chosen] != track.stringValue) track.stringValue = _ids[chosen];
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.HelpBox("The track is built by the same code as in the game and is not saved with the scene. Press Play to race.", MessageType.Info);
            if (GUILayout.Button("Look from the start line")) PreviewDriver.LookThroughCamera();
        }

        private void OnEnable()
        {
            TrackInfo[] tracks = Campaign.Tracks;
            _ids = Array.ConvertAll(tracks, track => track.Id);
            _names = Array.ConvertAll(tracks, track => track.Name);
        }
    }
}
