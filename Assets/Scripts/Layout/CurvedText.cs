using UnityEngine;
using TMPro;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
public class CurvedText : MonoBehaviour
{
    [Tooltip("Độ cong theo trục X. Giá trị âm làm chữ cong lên ở giữa, khớp mặt ribbon hiện tại.")]
    public float curve = -0.00012f;

    TMP_Text text;
    bool previewDirty;
    float renderedCurve = float.NaN;

    void OnEnable()
    {
        text = GetComponent<TMP_Text>();
        text.OnPreRenderText += Bend;
        text.havePropertiesChanged = true;
        text.SetVerticesDirty();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update += UpdatePreview;
#endif
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall -= RefreshPreview;
        UnityEditor.EditorApplication.update -= UpdatePreview;
#endif
        if (!text) return;
        text.OnPreRenderText -= Bend;
        text.havePropertiesChanged = true;
        text.SetVerticesDirty();
    }

#if UNITY_EDITOR
    void UpdatePreview()
    {
        if (previewDirty || renderedCurve != curve) RefreshPreview();
    }

    void RefreshPreview()
    {
        if (!this || !isActiveAndEnabled) return;
        if (!text) text = GetComponent<TMP_Text>();
        if (!text || !text.isActiveAndEnabled) return;
        text.ForceMeshUpdate();
        previewDirty = false;
        UnityEditor.SceneView.RepaintAll();
        UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
    }
#endif

    void OnValidate()
    {
        previewDirty = true;
        if (!text) text = GetComponent<TMP_Text>();
        if (!text) return;
        // Changing this component does not automatically invalidate TMP's geometry.
        // Request fresh vertices so the Inspector preview uses the new curve.
        text.havePropertiesChanged = true;
        text.SetVerticesDirty();
#if UNITY_EDITOR
        // OnValidate can run during deserialization; rebuild on the editor's next tick.
        UnityEditor.EditorApplication.delayCall -= RefreshPreview;
        UnityEditor.EditorApplication.delayCall += RefreshPreview;
#endif
    }

    void Bend(TMP_TextInfo info)
    {
        renderedCurve = curve;
        // TMP calls this with fresh vertices: never bend an already bent mesh.
        float left = float.PositiveInfinity, right = float.NegativeInfinity;
        for (int i = 0; i < info.characterCount; i++)
        {
            if (!info.characterInfo[i].isVisible) continue;
            var c = info.characterInfo[i];
            var vs = info.meshInfo[c.materialReferenceIndex].vertices;
            left = Mathf.Min(left, vs[c.vertexIndex].x);
            right = Mathf.Max(right, vs[c.vertexIndex + 2].x);
        }
        if (float.IsInfinity(left)) return;
        float center = (left + right) * .5f;
        float halfWidth = (right - left) * .5f;
        // Keep the arc centred vertically without moving the animated RectTransform.
        float offset = -curve * halfWidth * halfWidth * .5f;

        for (int i = 0; i < info.characterCount; i++)
        {
            if (!info.characterInfo[i].isVisible) continue;

            int mat = info.characterInfo[i].materialReferenceIndex;
            int v = info.characterInfo[i].vertexIndex;

            var vertices = info.meshInfo[mat].vertices;

            float x = (vertices[v].x + vertices[v + 2].x) * 0.5f - center;

            // Mặt ribbon hiện tại nâng nhẹ ở giữa và hạ ở hai đầu.
            // Dùng giá trị âm để chữ đi cùng chiều với biên dạng đó.
            float y = curve * x * x + offset;
            for (int j = 0; j < 4; j++)
                vertices[v + j].y += y;
        }

    }
}
