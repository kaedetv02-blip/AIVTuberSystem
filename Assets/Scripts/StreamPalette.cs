using UnityEngine;

/// <summary>
/// 配信画面の共通カラー。猫×Discord風のUIベース色と、キャラクター識別色を一か所で管理します。
/// </summary>
public static class StreamPalette
{
    // キャラクター識別色（リムライト・頭上ネームプレート・ギフトカードで共通）
    public static readonly Color Kuroe = new Color(0.25f, 0.85f, 1f, 1f);      // #40D9FF
    public static readonly Color Ruru = new Color(1f, 0.40f, 0.70f, 1f);       // #FF66B3

    // UIベース（Discord風）
    public static readonly Color Blurple = new Color(0.345f, 0.396f, 0.949f, 1f);
    public static readonly Color Ink = new Color(0.055f, 0.063f, 0.094f, 1f);  // #0E1018
    public static readonly Color Gold = new Color(1f, 0.91f, 0.48f, 1f);       // #FFE87A
    public static readonly Color LiveRed = new Color(1f, 0.23f, 0.36f, 1f);    // #FF3B5C

    public static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);
}
