using UnityEditor;
using UnityEditor.UI;

namespace SimpleFramework.Editor
{
    [CustomEditor(typeof(UIButtonSuper), true)]
    [CanEditMultipleObjects]
    public sealed class UIButtonSuperEditor : ButtonEditor
    {
        private SerializedProperty _buttonSounds;
        private SerializedProperty _canClick;
        private SerializedProperty _canDoubleClick;
        private SerializedProperty _doubleClickInterval;
        private SerializedProperty _onDoubleClick;
        private SerializedProperty _canLongPress;
        private SerializedProperty _responseOnceByPress;
        private SerializedProperty _longPressDuration;
        private SerializedProperty _onLongPress;

        protected override void OnEnable()
        {
            base.OnEnable();
            _buttonSounds = serializedObject.FindProperty("ButtonSounds");
            _canClick = serializedObject.FindProperty("CanClick");
            _canDoubleClick = serializedObject.FindProperty("CanDoubleClick");
            _doubleClickInterval = serializedObject.FindProperty("DoubleClickInterval");
            _onDoubleClick = serializedObject.FindProperty("OnDoubleClick");
            _canLongPress = serializedObject.FindProperty("CanLongPress");
            _responseOnceByPress = serializedObject.FindProperty("ResponseOnceByPress");
            _longPressDuration = serializedObject.FindProperty("LongPressDuration");
            _onLongPress = serializedObject.FindProperty("OnLongPress");
        }

        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            serializedObject.Update();

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(_buttonSounds);
            EditorGUILayout.PropertyField(_canClick);

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(_canDoubleClick);
            if (_canDoubleClick.boolValue)
            {
                EditorGUILayout.PropertyField(_doubleClickInterval);
                EditorGUILayout.PropertyField(_onDoubleClick);
            }

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(_canLongPress);
            if (_canLongPress.boolValue)
            {
                EditorGUILayout.PropertyField(_responseOnceByPress);
                EditorGUILayout.PropertyField(_longPressDuration);
                EditorGUILayout.PropertyField(_onLongPress);
            }

            serializedObject.ApplyModifiedProperties();
        }
    }
}
