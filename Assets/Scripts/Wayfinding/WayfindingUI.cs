using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Construit au demarrage un menu (Canvas) avec :
    ///  - un champ de recherche + liste pour le DEPART,
    ///  - un champ de recherche + liste pour la DESTINATION,
    ///  - un interrupteur Marche / Course,
    ///  - les boutons Aller et Stop.
    /// Aucune configuration manuelle requise : tout est cree par code.
    /// </summary>
    public class WayfindingUI : MonoBehaviour
    {
        private LocationRegistry _registry;
        private NPCNavigator _navigator;
        private FollowCamera _followCam;

        private InputField _depSearch;
        private Dropdown _depDropdown;
        private InputField _destSearch;
        private Dropdown _destDropdown;
        private Toggle _runToggle;
        private Text _status;

        private Font _font;

        private void Start()
        {
            NavMeshBootstrap.EnsureLoaded();

            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null)
                _font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            _registry = LocationRegistry.Instance;
            if (_registry == null)
            {
#if UNITY_2022_2_OR_NEWER
                _registry = FindFirstObjectByType<LocationRegistry>();
#else
                _registry = FindObjectOfType<LocationRegistry>();
#endif
                if (_registry == null)
                    _registry = gameObject.AddComponent<LocationRegistry>();
            }
            _navigator = FindNavigator();
#if UNITY_2022_2_OR_NEWER
            _followCam = FindFirstObjectByType<FollowCamera>();
#else
            _followCam = FindObjectOfType<FollowCamera>();
#endif

            if (_followCam != null && _navigator != null)
            {
                _followCam.SetTarget(_navigator.transform);
                _followCam.SetActive(true);
            }

            EnsureEventSystem();
            BuildUI();
            StartCoroutine(PopulateListsWhenReady());
        }

        private IEnumerator PopulateListsWhenReady()
        {
            for (int i = 0; i < 5; i++)
            {
                _registry.Refresh();
                if (_registry.All.Count > 0)
                    break;
                yield return null;
            }

            PopulateDropdown(_depDropdown, _registry.SearchNames(null));
            PopulateDropdown(_destDropdown, _registry.SearchNames(null));

            if (_registry.All.Count == 0)
                SetStatus("Aucun lieu. Menu Tools > EST map > Regenerer lieux (salles Doors + TMP).");
        }

        // ---------------------------------------------------------------- UI
        private void BuildUI()
        {
            var canvas = GetComponent<Canvas>();
            if (canvas == null)
                canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            canvas.sortingOrder = 100;
            var scaler = GetComponent<CanvasScaler>();
            if (scaler == null)
                scaler = gameObject.AddComponent<CanvasScaler>();
            // Pixel exact -> texte net (pas de mise a l'echelle floue).
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;
            scaler.dynamicPixelsPerUnit = 2f;
            if (GetComponent<GraphicRaycaster>() == null)
                gameObject.AddComponent<GraphicRaycaster>();

            var res = new DefaultControls.Resources();

            // Panneau principal (haut-gauche)
            GameObject panel = DefaultControls.CreatePanel(res);
            panel.name = "WayfindingPanel";
            Attach(panel, transform);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0, 1);
            prt.anchorMax = new Vector2(0, 1);
            prt.pivot = new Vector2(0, 1);
            prt.anchoredPosition = new Vector2(12, -12);
            prt.sizeDelta = new Vector2(330, 418);
            panel.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.92f);
            Transform p = panel.transform;

            MakeText(p, "Navigation - EST map", new Vector2(10, -8), new Vector2(310, 28), 20, FontStyle.Bold);

            MakeText(p, "Bleu=Salle  Vert=Classe  Orange=Service  Violet=Admin",
                new Vector2(10, -34), new Vector2(310, 18), 11, FontStyle.Normal);

            MakeText(p, "Depart", new Vector2(10, -54), new Vector2(150, 20), 15, FontStyle.Bold);
            _depSearch = MakeInput(p, "Rechercher le depart...", new Vector2(10, -76), new Vector2(310, 30));
            _depDropdown = MakeDropdown(p, new Vector2(10, -108), new Vector2(310, 30));

            MakeText(p, "Destination", new Vector2(10, -146), new Vector2(150, 20), 15, FontStyle.Bold);
            _destSearch = MakeInput(p, "Rechercher la destination...", new Vector2(10, -168), new Vector2(310, 30));
            _destDropdown = MakeDropdown(p, new Vector2(10, -200), new Vector2(310, 30));

            _runToggle = MakeToggle(p, "Course (sinon marche)", new Vector2(10, -236), new Vector2(310, 24));

            Button aller = MakeButton(p, "Aller", new Vector2(10, -266), new Vector2(150, 32),
                new Color(0.27f, 0.45f, 0.77f));
            Button stop = MakeButton(p, "Stop", new Vector2(170, -266), new Vector2(150, 32),
                new Color(0.75f, 0.30f, 0.27f));

            Button turnL = MakeButton(p, "Tourner gauche", new Vector2(10, -304), new Vector2(150, 30),
                new Color(0.35f, 0.40f, 0.48f));
            Button turnR = MakeButton(p, "Tourner droite", new Vector2(170, -304), new Vector2(150, 30),
                new Color(0.35f, 0.40f, 0.48f));

            _status = MakeText(p, "Choisis un depart et une destination.",
                new Vector2(10, -342), new Vector2(310, 48), 14, FontStyle.Normal);
            _status.color = new Color(0.2f, 0.2f, 0.2f);

            // Evenements
            _depSearch.onValueChanged.AddListener(q =>
                PopulateDropdown(_depDropdown, _registry.SearchNames(q)));
            _destSearch.onValueChanged.AddListener(q =>
                PopulateDropdown(_destDropdown, _registry.SearchNames(q)));
            _depDropdown.onValueChanged.AddListener(_ =>
                SyncSearchFromDropdown(_depDropdown, _depSearch));
            _destDropdown.onValueChanged.AddListener(_ =>
                SyncSearchFromDropdown(_destDropdown, _destSearch));
            _runToggle.onValueChanged.AddListener(on =>
            {
                if (_navigator != null) _navigator.SetRunning(on);
            });
            aller.onClick.AddListener(OnAller);
            stop.onClick.AddListener(OnStop);
            turnL.onClick.AddListener(() => { if (_navigator != null) _navigator.TurnLeft(); });
            turnR.onClick.AddListener(() => { if (_navigator != null) _navigator.TurnRight(); });
        }

        private NPCNavigator FindNavigator()
        {
            NPCNavigator nav = null;
#if UNITY_2023_1_OR_NEWER
            nav = FindFirstObjectByType<NPCNavigator>(FindObjectsInactive.Include);
#elif UNITY_2022_2_OR_NEWER
            nav = FindFirstObjectByType<NPCNavigator>();
            if (nav == null)
            {
                foreach (var n in Resources.FindObjectsOfTypeAll<NPCNavigator>())
                {
                    if (n.gameObject.scene.IsValid()) { nav = n; break; }
                }
            }
#else
            nav = FindObjectOfType<NPCNavigator>();
#endif
            if (nav == null)
            {
                var go = GameObject.Find("zakaria");
                if (go != null) nav = go.GetComponent<NPCNavigator>();
            }
            return nav;
        }

        private void OnAller()
        {
            if (_navigator == null) _navigator = FindNavigator();
            if (_navigator == null)
            {
                SetStatus("Erreur : NPCNavigator introuvable. Relance Tools > EST map > Remplacer zakaria par X Bot.");
                return;
            }
            _registry.Refresh();

            NavLocation dep = ResolveLocation(_depDropdown, _depSearch);
            NavLocation dest = ResolveLocation(_destDropdown, _destSearch);

            if (dep == null || dest == null)
            {
                if (_registry.All.Count == 0)
                {
                    SetStatus("Aucun lieu dans la scene. Tools > EST map > Regenerer lieux.");
                    return;
                }

                string depHint = SelectedName(_depDropdown) ?? _depSearch?.text?.Trim() ?? "?";
                string destHint = SelectedName(_destDropdown) ?? _destSearch?.text?.Trim() ?? "?";
                if (dep == null && dest == null)
                    SetStatus($"Lieux introuvables : «{depHint}» et «{destHint}».");
                else if (dep == null)
                    SetStatus($"Depart introuvable : «{depHint}». Choisis un lieu dans la liste.");
                else
                    SetStatus($"Destination introuvable : «{destHint}». Choisis un lieu dans la liste.");
                return;
            }

            string depName = dep.displayName;
            string destName = dest.displayName;
            if (dep == dest)
            {
                SetStatus("Le depart et la destination sont identiques.");
                return;
            }

            NavMeshBootstrap.EnsureLoaded();

            Vector3 depNav = dep.NavPosition;
            Vector3 destNav = dest.NavPosition;
            Vector3 destDoor = dest.DoorPosition;

            if (!WalkwayRouter.SnapRoutePoint(dep.DoorPosition, out depNav))
                depNav = dep.DoorPosition;
            if (!WalkwayRouter.SnapRoutePoint(dest.DoorPosition, out destNav))
                destNav = dest.DoorPosition;

            _navigator.SetRunning(_runToggle.isOn);
            StartCoroutine(StartRouteAfterReady(depName, destName, dep.DoorPosition, dest.DoorPosition, depNav, destDoor));
        }

        private IEnumerator StartRouteAfterReady(
            string depName, string destName,
            Vector3 depDoor, Vector3 destDoorPos,
            Vector3 depNav, Vector3 destDoor)
        {
            SetStatus($"Preparation : {depName} -> {destName}...");

            for (int i = 0; i < 60; i++)
            {
                NavMeshBootstrap.EnsureLoaded();
                yield return null;
            }

            _navigator.WarpTo(depNav);
            yield return null;
            _navigator.WarpTo(depNav);

            bool ok = false;
            float meters = 0f;

            if (WalkwayRouter.TryBuildRouteToDoor(
                    depDoor, destDoorPos, _registry.All, out var route, out meters))
            {
                ok = _navigator.GoToRoute(route, destDoor, true);
            }

            if (!ok)
                ok = _navigator.GoTo(destDoor);

            if (_followCam != null)
            {
                _followCam.SetTarget(_navigator.transform);
                _followCam.SetActive(true);
            }

            SetStatus(ok
                ? (meters > 0.1f
                    ? $"En route : {depName}  ->  {destName}  (~{meters:0} m)"
                    : $"En route : {depName}  ->  {destName}")
                : "Trajet impossible. Lance Tools > EST map > Reparer TOUT.");
        }

        private void OnStop()
        {
            if (_navigator != null) _navigator.StopNav();
            SetStatus("Trajet arrete.");
        }

        private void SetStatus(string s)
        {
            if (_status != null) _status.text = s;
        }

        // ------------------------------------------------------------ helpers
        private NavLocation ResolveLocation(Dropdown dd, InputField search)
        {
            if (_registry == null)
                return null;

            string fromDropdown = SelectedName(dd);
            if (!string.IsNullOrWhiteSpace(fromDropdown))
            {
                NavLocation loc = _registry.Find(fromDropdown);
                if (loc != null)
                    return loc;
            }

            if (search != null && !string.IsNullOrWhiteSpace(search.text))
            {
                NavLocation loc = _registry.Find(search.text.Trim());
                if (loc != null)
                    return loc;
            }

            return null;
        }

        private static void SyncSearchFromDropdown(Dropdown dd, InputField search)
        {
            if (dd == null || search == null || dd.options == null || dd.options.Count == 0)
                return;
            string name = LocationNaming.ResolveMenuSelection(
                dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text);
            if (!string.IsNullOrEmpty(name))
                search.text = name;
        }

        private static string SelectedName(Dropdown dd)
        {
            if (dd == null || dd.options == null || dd.options.Count == 0)
                return null;
            string menu = dd.options[Mathf.Clamp(dd.value, 0, dd.options.Count - 1)].text;
            return LocationNaming.ResolveMenuSelection(menu);
        }

        private static void PopulateDropdown(Dropdown dd, List<string> names)
        {
            if (dd == null) return;

            string previous = SelectedName(dd);
            dd.ClearOptions();

            if (names == null || names.Count == 0)
            {
                dd.RefreshShownValue();
                return;
            }

            dd.AddOptions(names);

            int idx = 0;
            if (!string.IsNullOrEmpty(previous))
            {
                string prevResolved = LocationNaming.ResolveMenuSelection(previous);
                for (int i = 0; i < names.Count; i++)
                {
                    if (string.Equals(
                            LocationNaming.ResolveMenuSelection(names[i]),
                            prevResolved,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        idx = i;
                        break;
                    }
                }
            }

            dd.value = idx;
            dd.RefreshShownValue();
        }

        private static void Attach(GameObject go, Transform parent)
        {
            go.transform.SetParent(parent, false);
        }

        private void SetFont(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Text>(true))
                if (t.font == null || t.font.name != _font.name)
                    t.font = _font;
        }

        private static void PlaceTopLeft(GameObject go, Vector2 pos, Vector2 size)
        {
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private Text MakeText(Transform parent, string text, Vector2 pos, Vector2 size,
            int fontSize, FontStyle style)
        {
            var go = DefaultControls.CreateText(new DefaultControls.Resources());
            Attach(go, parent);
            PlaceTopLeft(go, pos, size);
            var t = go.GetComponent<Text>();
            t.text = text;
            t.font = _font;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = Color.black;
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private InputField MakeInput(Transform parent, string placeholder, Vector2 pos, Vector2 size)
        {
            var go = DefaultControls.CreateInputField(new DefaultControls.Resources());
            Attach(go, parent);
            PlaceTopLeft(go, pos, size);
            go.GetComponent<Image>().color = Color.white;
            SetFont(go);
            var inp = go.GetComponent<InputField>();
            if (inp.placeholder is Text ph) { ph.text = placeholder; ph.font = _font; ph.fontSize = 15; }
            if (inp.textComponent != null) { inp.textComponent.font = _font; inp.textComponent.fontSize = 15; }
            return inp;
        }

        private Dropdown MakeDropdown(Transform parent, Vector2 pos, Vector2 size)
        {
            var go = DefaultControls.CreateDropdown(new DefaultControls.Resources());
            Attach(go, parent);
            PlaceTopLeft(go, pos, size);
            go.GetComponent<Image>().color = Color.white;
            SetFont(go);
            var dd = go.GetComponent<Dropdown>();
            if (dd.captionText != null) dd.captionText.fontSize = 15;
            if (dd.itemText != null) dd.itemText.fontSize = 15;
            return dd;
        }

        private Toggle MakeToggle(Transform parent, string label, Vector2 pos, Vector2 size)
        {
            var go = DefaultControls.CreateToggle(new DefaultControls.Resources());
            Attach(go, parent);
            PlaceTopLeft(go, pos, size);
            SetFont(go);
            var lbl = go.GetComponentInChildren<Text>(true);
            if (lbl != null) { lbl.text = label; lbl.font = _font; lbl.color = Color.black; }
            return go.GetComponent<Toggle>();
        }

        private Button MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Color color)
        {
            var go = DefaultControls.CreateButton(new DefaultControls.Resources());
            Attach(go, parent);
            PlaceTopLeft(go, pos, size);
            go.GetComponent<Image>().color = color;
            var t = go.GetComponentInChildren<Text>(true);
            if (t != null) { t.text = label; t.font = _font; t.color = Color.white; t.fontStyle = FontStyle.Bold; t.fontSize = 15; }
            return go.GetComponent<Button>();
        }

        private static void EnsureEventSystem()
        {
#if UNITY_2022_2_OR_NEWER
            if (FindFirstObjectByType<EventSystem>() != null) return;
#else
            if (FindObjectOfType<EventSystem>() != null) return;
#endif
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#elif ENABLE_INPUT_SYSTEM
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }
    }
}
