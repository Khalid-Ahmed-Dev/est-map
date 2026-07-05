using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ESTMap.Environment
{
    /// <summary>
    /// Cycle automatique toutes les 2 minutes : nuageux, ensoleille, automne, hiver.
    /// </summary>
    [DisallowMultipleComponent]
    public class ESTSeasonWeatherCycle : MonoBehaviour
    {
        public enum ClimateMode
        {
            Nuageux = 0,
            Ensoleille = 1,
            Automne = 2,
            Hiver = 3
        }

        [Serializable]
        struct ClimatePreset
        {
            public string label;
            public Color lightColor;
            public float lightIntensity;
            public Vector3 lightEuler;
            public Color ambientSky;
            public Color ambientEquator;
            public Color ambientGround;
            public bool fogEnabled;
            public Color fogColor;
            public float fogDensity;
        }

        [Header("Timing")]
        [SerializeField] float modeDurationSeconds = 120f;
        [SerializeField] float transitionSeconds = 5f;
        [SerializeField] bool showHudLabel = true;

        [Header("References (auto si vide)")]
        [SerializeField] Light sunLight;
        GUIStyle _hudStyle;

        static readonly ClimatePreset[] Presets =
        {
            new ClimatePreset
            {
                label = "Nuageux",
                lightColor = new Color(0.78f, 0.82f, 0.88f),
                lightIntensity = 0.55f,
                lightEuler = new Vector3(55f, -25f, 0f),
                ambientSky = new Color(0.45f, 0.5f, 0.58f),
                ambientEquator = new Color(0.4f, 0.43f, 0.48f),
                ambientGround = new Color(0.32f, 0.34f, 0.36f),
                fogEnabled = true,
                fogColor = new Color(0.62f, 0.66f, 0.72f),
                fogDensity = 0.0025f
            },
            new ClimatePreset
            {
                label = "Ensoleille",
                lightColor = new Color(1f, 0.96f, 0.84f),
                lightIntensity = 1.25f,
                lightEuler = new Vector3(48f, -30f, 0f),
                ambientSky = new Color(0.62f, 0.74f, 0.92f),
                ambientEquator = new Color(0.56f, 0.58f, 0.52f),
                ambientGround = new Color(0.38f, 0.36f, 0.3f),
                fogEnabled = false,
                fogColor = new Color(0.7f, 0.8f, 0.95f),
                fogDensity = 0.001f
            },
            new ClimatePreset
            {
                label = "Automne",
                lightColor = new Color(1f, 0.78f, 0.5f),
                lightIntensity = 0.85f,
                lightEuler = new Vector3(32f, -45f, 0f),
                ambientSky = new Color(0.72f, 0.55f, 0.38f),
                ambientEquator = new Color(0.58f, 0.42f, 0.28f),
                ambientGround = new Color(0.35f, 0.28f, 0.2f),
                fogEnabled = true,
                fogColor = new Color(0.82f, 0.62f, 0.42f),
                fogDensity = 0.003f
            },
            new ClimatePreset
            {
                label = "Hiver",
                lightColor = new Color(0.82f, 0.9f, 1f),
                lightIntensity = 0.65f,
                lightEuler = new Vector3(22f, -15f, 0f),
                ambientSky = new Color(0.55f, 0.62f, 0.75f),
                ambientEquator = new Color(0.48f, 0.52f, 0.58f),
                ambientGround = new Color(0.42f, 0.44f, 0.46f),
                fogEnabled = true,
                fogColor = new Color(0.88f, 0.9f, 0.94f),
                fogDensity = 0.004f
            }
        };

        ClimateMode _current = ClimateMode.Ensoleille;
        ClimateMode _target = ClimateMode.Ensoleille;
        float _modeTimer;
        float _blend;

        ClimatePreset _from;
        ClimatePreset _to;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoBootstrap()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name != "MainScene") return;
            if (FindAnyObjectByType<ESTSeasonWeatherCycle>() != null) return;

            var go = new GameObject("EST_Environment");
            go.AddComponent<ESTSeasonWeatherCycle>();
        }

        void Awake()
        {
            if (sunLight == null)
            {
                var lightGo = GameObject.Find("Directional Light");
                if (lightGo != null) sunLight = lightGo.GetComponent<Light>();
                if (sunLight == null) sunLight = FindAnyObjectByType<Light>();
            }

            _from = Presets[(int)_current];
            _to = _from;
            ApplyPreset(_from, 1f);
        }

        void Update()
        {
            _modeTimer += Time.deltaTime;

            if (_modeTimer >= modeDurationSeconds)
            {
                _modeTimer = 0f;
                _current = _target;
                _target = (ClimateMode)(((int)_target + 1) % Presets.Length);
                _from = Presets[(int)_current];
                _to = Presets[(int)_target];
                _blend = 0f;
            }

            if (_blend < 1f)
            {
                _blend = Mathf.Min(1f, _blend + Time.deltaTime / Mathf.Max(0.1f, transitionSeconds));
                ApplyPreset(LerpPreset(_from, _to, _blend), _blend);
            }
        }

        static ClimatePreset LerpPreset(ClimatePreset a, ClimatePreset b, float t)
        {
            return new ClimatePreset
            {
                label = t < 0.5f ? a.label : b.label,
                lightColor = Color.Lerp(a.lightColor, b.lightColor, t),
                lightIntensity = Mathf.Lerp(a.lightIntensity, b.lightIntensity, t),
                lightEuler = Vector3.Lerp(a.lightEuler, b.lightEuler, t),
                ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t),
                ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
                ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t),
                fogEnabled = t < 0.5f ? a.fogEnabled : b.fogEnabled,
                fogColor = Color.Lerp(a.fogColor, b.fogColor, t),
                fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t)
            };
        }

        void ApplyPreset(ClimatePreset p, float _)
        {
            if (sunLight != null)
            {
                sunLight.color = p.lightColor;
                sunLight.intensity = p.lightIntensity;
                sunLight.transform.rotation = Quaternion.Euler(p.lightEuler);
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.ambientSky;
            RenderSettings.ambientEquatorColor = p.ambientEquator;
            RenderSettings.ambientGroundColor = p.ambientGround;

            RenderSettings.fog = p.fogEnabled;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = p.fogColor;
            RenderSettings.fogDensity = p.fogDensity;
        }

        void OnGUI()
        {
            if (!showHudLabel) return;

            if (_hudStyle == null)
            {
                _hudStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 16,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
            }

            string label = Presets[(int)(_blend < 0.5f ? _current : _target)].label;
            float remaining = Mathf.Max(0f, modeDurationSeconds - _modeTimer);
            GUI.Label(new Rect(16f, 16f, 420f, 28f),
                $"Meteo EST : {label}  ({remaining:0}s)", _hudStyle);
        }
    }
}
