using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(Fighter2DFacingController))]
public sealed class Fighter2DFacingControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Facing Actions", EditorStyles.boldLabel);

        Fighter2DFacingController controller = (Fighter2DFacingController)target;

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Face Left"))
            {
                Undo.RecordObject(controller, "Face Fighter Left");
                controller.FaceLeft();
                EditorUtility.SetDirty(controller);
            }

            if (GUILayout.Button("Face Right"))
            {
                Undo.RecordObject(controller, "Face Fighter Right");
                controller.FaceRight();
                EditorUtility.SetDirty(controller);
            }
        }

        if (GUILayout.Button("Apply Facing"))
        {
            Undo.RecordObject(controller, "Apply Fighter Facing");
            controller.ApplyFacing();
            EditorUtility.SetDirty(controller);
        }

        EditorGUILayout.HelpBox(
            "Assign BURLY-MAN_1_swordsman_model as Visual Root. The buttons mirror only the visual model and keep the Fighter2D physics root unchanged.",
            MessageType.Info);
    }
}
