using System;
using System.Collections.Generic;
using UnityEngine;

public class ThemeManager : MonoBehaviour
{
    public enum House
    {
        None,
        Gryffindor,
        Slytherin,
        Ravenclaw,
        Hufflepuff
    }

    [Serializable]
    public class HouseTheme
    {
        public House house;
        public Texture2D scarfTexture;
        public AudioClip selectSfx;
    }

    public List<HouseTheme> themes = new List<HouseTheme>();
    public ThemePopup popup;
    public AudioClip confirmSfx;

    public static event Action<House> ThemeConfirmed;

    ChessBoard _activeBoard;
    House _selectedHouse = House.None;

    AudioSource _audio;

    readonly Dictionary<House, HouseTheme> _themeMap = new Dictionary<House, HouseTheme>();

    readonly List<Renderer> _bodyRenderers = new List<Renderer>();
    readonly List<Renderer> _scarfRenderers = new List<Renderer>();

    readonly Dictionary<Renderer, Material> _originalBodyMats = new Dictionary<Renderer, Material>();
    readonly Dictionary<Renderer, Material> _originalScarfMats = new Dictionary<Renderer, Material>();

    Material _runtimeBodyMaterial;
    Material _scarfTemplateMat;

    

    void Awake()
    {
        _audio = GetComponent<AudioSource>();
        if (_audio == null) _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = 0f;

        _themeMap.Clear();
        for (int i = 0; i < themes.Count; i++)
        {
            var t = themes[i];
            if (t == null) continue;
            if (!_themeMap.ContainsKey(t.house)) _themeMap.Add(t.house, t);
        }
    }

    void OnEnable()
    {
        Debug.Log("[ThemeManager] OnEnable subscribe");
        ChessBoard.BoardPlaced += OnBoardPlaced;
    }

    void OnDisable()
    {
        Debug.Log("[ThemeManager] OnDisable unsubscribe");
        ChessBoard.BoardPlaced -= OnBoardPlaced;
    }

    void OnBoardPlaced()
    {
        Debug.Log("[ThemeManager] OnBoardPlaced received");
        _activeBoard = FindActiveBoard();
        if (_activeBoard == null) return;

        CollectRenderers(_activeBoard);
        CacheOriginalMaterials();

        _selectedHouse = House.None;
        RestoreOriginal();

     
    }

    public void ShowPopupNow()
    {
        Debug.Log("[ThemeManager] ShowPopupNow()");
        if (popup != null)
            popup.Show(this);
        else
            Debug.LogError("[ThemeManager] popup is NULL");
    }


    ChessBoard FindActiveBoard()
    {
        var boards = FindObjectsOfType<ChessBoard>(true);
        if (boards == null || boards.Length == 0) return null;
        if (boards.Length == 1) return boards[0];

        for (int i = 0; i < boards.Length; i++)
            if (boards[i] != null && boards[i].gameObject.activeInHierarchy)
                return boards[i];

        return boards[0];
    }

    void CollectRenderers(ChessBoard board)
    {
        _bodyRenderers.Clear();
        _scarfRenderers.Clear();

        var renderers = board.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            if (r is SpriteRenderer) continue;

            var n = r.gameObject.name.ToLowerInvariant();
            if (n.Contains("scarf")) _scarfRenderers.Add(r);
            else _bodyRenderers.Add(r);
        }
    }

    void CacheOriginalMaterials()
    {
        _originalBodyMats.Clear();
        _originalScarfMats.Clear();

        for (int i = 0; i < _bodyRenderers.Count; i++)
        {
            var r = _bodyRenderers[i];
            if (r == null) continue;
            if (!_originalBodyMats.ContainsKey(r)) _originalBodyMats.Add(r, r.sharedMaterial);
        }

        for (int i = 0; i < _scarfRenderers.Count; i++)
        {
            var r = _scarfRenderers[i];
            if (r == null) continue;
            if (!_originalScarfMats.ContainsKey(r)) _originalScarfMats.Add(r, r.sharedMaterial);
        }

        if (_scarfRenderers.Count > 0 && _scarfRenderers[0] != null)
            _scarfTemplateMat = _scarfRenderers[0].sharedMaterial;
    }

    public void ToggleHouse(House house)
    {
        if (_activeBoard == null) return;

        if (_selectedHouse == house)
        {
            _selectedHouse = House.None;
            RestoreOriginal();
            return;
        }

        _selectedHouse = house;
        ApplyHouse(house);

        if (_themeMap.TryGetValue(house, out var t) && t != null && t.selectSfx != null)
            _audio.PlayOneShot(t.selectSfx);
    }

    public void Confirm()
    {
        if (confirmSfx != null) _audio.PlayOneShot(confirmSfx);
        if (popup != null) popup.Hide();
        ThemeConfirmed?.Invoke(_selectedHouse);
    }

    void RestoreOriginal()
    {
        foreach (var kv in _originalBodyMats)
            if (kv.Key != null) kv.Key.sharedMaterial = kv.Value;

        foreach (var kv in _originalScarfMats)
            if (kv.Key != null) kv.Key.sharedMaterial = kv.Value;
    }

    void ApplyHouse(House house)
    {
        if (!_themeMap.TryGetValue(house, out var t) || t == null) return;

        ApplyBodyColor(house);
        ApplyScarfTexture(t.scarfTexture);
    }

    void ApplyBodyColor(House house)
    {
        var c = GetBodyColor(house);

        if (_runtimeBodyMaterial == null && _bodyRenderers.Count > 0 && _bodyRenderers[0] != null)
            _runtimeBodyMaterial = new Material(_bodyRenderers[0].sharedMaterial);

        if (_runtimeBodyMaterial == null) return;

        if (_runtimeBodyMaterial.HasProperty("_BaseColor")) _runtimeBodyMaterial.SetColor("_BaseColor", c);
        else if (_runtimeBodyMaterial.HasProperty("_Color")) _runtimeBodyMaterial.SetColor("_Color", c);

        for (int i = 0; i < _bodyRenderers.Count; i++)
            if (_bodyRenderers[i] != null)
                _bodyRenderers[i].sharedMaterial = _runtimeBodyMaterial;
    }

    void ApplyScarfTexture(Texture2D tex)
    {
        if (tex == null) return;
        if (_scarfTemplateMat == null) return;

        var mat = new Material(_scarfTemplateMat);

        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        else if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);

        for (int i = 0; i < _scarfRenderers.Count; i++)
            if (_scarfRenderers[i] != null)
                _scarfRenderers[i].sharedMaterial = mat;
    }

    Color GetBodyColor(House house)
    {
        switch (house)
        {
            case House.Gryffindor: return new Color32(146, 37, 31, 255);
            case House.Slytherin:  return new Color32(25, 86, 55, 255);
            case House.Ravenclaw:  return new Color32(26, 64, 110, 255);
            case House.Hufflepuff: return new Color32(201, 162, 38, 255);
            default: return Color.white;
        }
    }
}
