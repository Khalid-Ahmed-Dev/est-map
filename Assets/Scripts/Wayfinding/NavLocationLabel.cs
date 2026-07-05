using TMPro;
using UnityEngine;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Etiquette 3D au-dessus de chaque porte + pastille couleur sur le couloir.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavLocation))]
    public class NavLocationLabel : MonoBehaviour
    {
        [Header("Etiquette")]
        public float labelHeight = 2.35f;
        public float fontSize = 3.2f;
        public float signRadius = 0.45f;

        NavLocation _loc;
        TextMeshPro _text;
        Transform _sign;
        static TMP_FontAsset _font;

        void Awake()
        {
            _loc = GetComponent<NavLocation>();
        }

        void Start()
        {
            BuildVisuals();
        }

        void LateUpdate()
        {
            if (_text == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 toCam = _text.transform.position - cam.transform.position;
            if (toCam.sqrMagnitude > 0.01f)
                _text.transform.rotation = Quaternion.LookRotation(toCam);
        }

        public void BuildVisuals()
        {
            if (_loc == null)
                _loc = GetComponent<NavLocation>();
            if (_loc == null || string.IsNullOrWhiteSpace(_loc.displayName))
                return;

            if (_text == null)
                _text = CreateText();
            if (_sign == null)
                _sign = CreateFloorSign();

            var kind = LocationNaming.InferKind(_loc.displayName);
            Color color = LocationNaming.ColorForKind(kind);

            Vector3 door = _loc.DoorPosition;
            _text.transform.position = door + Vector3.up * labelHeight;
            _text.text = LocationNaming.WorldLabel(_loc.displayName);
            _text.fontSize = fontSize;
            _text.color = color;
            _text.outlineWidth = 0.22f;
            _text.outlineColor = new Color(0f, 0f, 0f, 0.85f);

            Vector3 onWalk = door;
            if (WalkwayRouter.SnapRoutePoint(door, out Vector3 snapped))
                onWalk = snapped;

            _sign.position = onWalk + Vector3.up * 0.06f;
            var rend = _sign.GetComponent<Renderer>();
            if (rend != null)
                rend.material.color = color;
        }

        TextMeshPro CreateText()
        {
            var go = new GameObject("Label3D");
            go.transform.SetParent(transform, true);

            var tmp = go.AddComponent<TextMeshPro>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = fontSize;
            tmp.rectTransform.sizeDelta = new Vector2(4f, 2f);
            tmp.enableWordWrapping = true;

            if (_font == null)
            {
                _font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
                if (_font == null)
                    _font = TMP_Settings.defaultFontAsset;
            }
            if (_font != null)
                tmp.font = _font;

            return tmp;
        }

        Transform CreateFloorSign()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "CouloirSign";
            go.transform.SetParent(transform, true);
            go.transform.localScale = new Vector3(signRadius * 2f, 0.04f, signRadius * 2f);

            var col = go.GetComponent<Collider>();
            if (col != null)
                Destroy(col);

            var rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                rend.material = new Material(shader);
            }

            return go.transform;
        }
    }
}
