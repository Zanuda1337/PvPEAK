using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace PvPEAK.ContourTool;

[BepInPlugin("com.pvpeak.contourtool", "PvPEAK Contour Tool", "1.0.0")]
public sealed class ContourTool : BaseUnityPlugin
{
    [Serializable]
    private sealed class Contours
    {
        public int version = 1;
        public string scene = "";
        public List<Vector3> spawn = new();
        public List<Vector3> summit = new();
    }

    private readonly Contours _contours = new();
    private readonly List<LineRenderer> _lines = new();
    private string _path = "";
    private string _message = "";
    private bool _loadFailed;
    private bool _visible = true;
    private float _resetUntil;
    private Material? _material;

    private void Awake()
    {
        _path = Path.Combine(Paths.ConfigPath, "PvPEAK.contours.json");
        Load();
    }

    private void Update()
    {
        Keyboard? keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.f5Key.wasPressedThisFrame)
        {
            _visible = !_visible;
            UpdateVisibility();
        }
        if (!_visible) return;
        if (keyboard.f8Key.wasPressedThisFrame)
        {
            if (Time.unscaledTime <= _resetUntil && _resetUntil > 0)
                ResetContours();
            else
            {
                _resetUntil = Time.unscaledTime + 4f;
                _message = "Press F8 again within 4 seconds to erase both contours.";
            }
        }
        if (keyboard.f6Key.wasPressedThisFrame) AddPoint(_contours.spawn, "Spawn");
        if (keyboard.f7Key.wasPressedThisFrame) AddPoint(_contours.summit, "Summit");
        UpdateVisibility();
    }

    private void AddPoint(List<Vector3> points, string label)
    {
        if (_loadFailed) { _message = "Could not load file; fix it or reset with F8 twice."; return; }
        string scene = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(scene)) { _message = "No active scene."; return; }
        if (!string.IsNullOrEmpty(_contours.scene) && _contours.scene != scene)
        {
            _message = $"Contours belong to {_contours.scene}; current scene is {scene}.";
            return;
        }
        Character character = Character.localCharacter;
        if (!character || !character.CanDoInput() || !character.data.isGrounded)
        {
            _message = "Stand on the ground and close menus before recording.";
            return;
        }
        RaycastHit[] hits = Physics.RaycastAll(character.Center + Vector3.up * 0.1f, Vector3.down, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            if (!hit.collider || hit.normal.y < 0.7f || hit.collider.transform.IsChildOf(character.transform) ||
                (character.refs?.ragdoll != null && character.refs.ragdoll.colliderList != null && character.refs.ragdoll.colliderList.Contains(hit.collider)))
                continue;
            string previousScene = _contours.scene;
            _contours.scene = scene;
            points.Add(hit.point);
            if (!Save()) { points.RemoveAt(points.Count - 1); _contours.scene = previousScene; return; }
            _message = $"{label} point {points.Count}: {hit.point.x:F2}, {hit.point.y:F2}, {hit.point.z:F2}";
            RebuildLines();
            return;
        }
        _message = "No suitable surface found below the player.";
    }

    private void ResetContours()
    {
        _resetUntil = 0;
        // Do not discard the in-memory contours if the file cannot be replaced.
        var oldSpawn = new List<Vector3>(_contours.spawn);
        var oldSummit = new List<Vector3>(_contours.summit);
        string oldScene = _contours.scene;
        _contours.spawn.Clear();
        _contours.summit.Clear();
        _contours.scene = "";
        if (!Save())
        {
            _contours.spawn.AddRange(oldSpawn);
            _contours.summit.AddRange(oldSummit);
            _contours.scene = oldScene;
            return;
        }
        _loadFailed = false;
        _message = "Both contours erased.";
        RebuildLines();
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            Contours data = JsonUtility.FromJson<Contours>(File.ReadAllText(_path));
            if (data == null || data.version != 1 || data.spawn == null || data.summit == null ||
                ((data.spawn.Count > 0 || data.summit.Count > 0) && string.IsNullOrEmpty(data.scene)))
                throw new FormatException("Invalid or unsupported contour file.");
            _contours.scene = data.scene;
            _contours.spawn.AddRange(data.spawn);
            _contours.summit.AddRange(data.summit);
            RebuildLines();
        }
        catch (Exception e)
        {
            _loadFailed = true;
            _message = "Could not load contour file; see BepInEx log.";
            Logger.LogError(e);
        }
    }

    private bool Save()
    {
        string temporary = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            File.WriteAllText(temporary, JsonUtility.ToJson(_contours, true));
            if (File.Exists(_path)) File.Replace(temporary, _path, null);
            else File.Move(temporary, _path);
            return true;
        }
        catch (Exception e)
        {
            _message = "Could not save contour file; see BepInEx log.";
            Logger.LogError(e);
            return false;
        }
    }

    private void RebuildLines()
    {
        foreach (LineRenderer line in _lines) if (line) Destroy(line.gameObject);
        _lines.Clear();
        Shader shader = Shader.Find("Sprites/Default");
        if (!shader) { _message = "Line shader unavailable; see BepInEx log."; Logger.LogWarning(_message); return; }
        if (!_material) _material = new Material(shader);
        DrawContour(_contours.spawn, Color.cyan);
        DrawContour(_contours.summit, Color.yellow);
        UpdateVisibility();
    }

    private void DrawContour(List<Vector3> points, Color color)
    {
        if (points.Count == 0) return;
        var obj = new GameObject("PvPEAK contour");
        obj.transform.SetParent(transform, false);
        var line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.material = _material;
        line.startColor = line.endColor = color;
        line.startWidth = line.endWidth = 0.08f;
        line.loop = points.Count >= 3;
        line.positionCount = points.Count;
        for (int i = 0; i < points.Count; i++) line.SetPosition(i, points[i] + Vector3.up * 0.08f);
        _lines.Add(line);
        // A vertical marker makes even a single point visible.
        foreach (Vector3 point in points)
        {
            var marker = new GameObject("PvPEAK contour point");
            marker.transform.SetParent(transform, false);
            var markLine = marker.AddComponent<LineRenderer>();
            markLine.useWorldSpace = true;
            markLine.material = _material;
            markLine.startColor = markLine.endColor = color;
            markLine.startWidth = markLine.endWidth = 0.1f;
            markLine.positionCount = 2;
            markLine.SetPosition(0, point + Vector3.up * 0.08f);
            markLine.SetPosition(1, point + Vector3.up * 0.7f);
            _lines.Add(markLine);
        }
    }

    private void UpdateVisibility()
    {
        bool show = _visible && _contours.scene == SceneManager.GetActiveScene().name;
        foreach (LineRenderer line in _lines) if (line) line.enabled = show;
    }

    private void OnGUI()
    {
        if (!_visible) return;
        GUI.Box(new Rect(10, 10, 570, 105), "PvPEAK contour tool");
        GUI.Label(new Rect(20, 32, 550, 22), $"F6: spawn (cyan) {_contours.spawn.Count}   F7: summit (yellow) {_contours.summit.Count}");
        GUI.Label(new Rect(20, 52, 550, 22), "F8 twice: erase both   F5: hide/show");
        GUI.Label(new Rect(20, 74, 550, 34), _message);
    }

    private void OnDestroy()
    {
        foreach (LineRenderer line in _lines) if (line) Destroy(line.gameObject);
        if (_material) Destroy(_material);
    }
}
