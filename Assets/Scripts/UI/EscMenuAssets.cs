using UnityEngine;
using TMPro;

/// <summary>
/// Ресурсы ESC-меню для сцен без собственного UI меню (см. EscapeMenuBootstrap).
/// Ассет лежит в Assets/Resources/EscMenuAssets.asset.
/// </summary>
public class EscMenuAssets : ScriptableObject
{
    [Tooltip("Шрифт с кириллицей для меню, построенного кодом (MainFont SDF).")]
    public TMP_FontAsset font;
}
