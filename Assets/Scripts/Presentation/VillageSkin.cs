using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    internal static class VillageSkin
    {
        internal enum Finish { Water, Wood, Coral, Ink, Inset, Mint }
        private static readonly Dictionary<Finish, Sprite> Frames = new Dictionary<Finish, Sprite>();
        private static Font _display;
        internal static Font Display => _display != null ? _display :
            (_display = Resources.Load<Font>("Fonts/DotGothic16-Regular") ?? UIFontHelper.GetJapaneseFont());

        private static Color32 Rgb(int rgb) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        // Fixed pixel borders and a stretchable center keep the corners crisp on wide panels.
        internal static Sprite Frame(Finish style)
        {
            if (Frames.TryGetValue(style, out var cached) && cached != null) return cached;
            int[] tones = style switch
            {
                Finish.Wood => new[] { 0x432738,0x874633,0xe39646,0xffcb71,0xffedaa },
                Finish.Coral => new[] { 0x492438,0x862e3e,0xbd4750,0xe77663,0xffc487 },
                Finish.Water => new[] { 0x122c40,0x164357,0x27647a,0x40879a,0x81c9c0 },
                Finish.Mint => new[] { 0x133239,0x23605c,0x62b8a4,0x99e0bb,0xe3ffd1 },
                Finish.Inset => new[] { 0x112839,0x41606a,0x284452,0x284452,0x335260 },
                _ => new[] { 0x102030,0x784739,0xd19759,0x1b3546,0x375463 }
            };
            bool panel = style == Finish.Ink || style == Finish.Inset;
            var tex = new Texture2D(20,20,TextureFormat.RGBA32,false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y=0; y<20; y++)
            for (int x=0; x<20; x++)
            {
                int dx = Mathf.Min(x,19-x), dy = Mathf.Min(y,19-y);
                int d = Mathf.Min(dx,dy,dx+dy-4);
                int band = d < 2 ? 0 : d == 2 ? 1 : d == 3 ? 2 : 3;
                if (d >= 4 && y >= 14) band = 4;
                if (!panel && d >= 3 && y < 6) band = y < 5 ? 1 : 2;
                if (style == Finish.Ink && dx == 5 && dy == 5) band = 2;
                tex.SetPixel(x,y,d < 0 ? Color.clear : Rgb(tones[band]));
            }
            tex.Apply(false,true);
            return Frames[style] = Sprite.Create(tex,new Rect(0,0,20,20),Vector2.one * .5f,100,0,
                SpriteMeshType.FullRect,new Vector4(9,9,9,9));
        }

        internal static void Panel(Image img, string name, Color fallback)
        {
            if (name == "Fill" || name == "BarBg" || name == "LoadingOverlay" || fallback.a < .5f)
            {
                img.color = fallback;
                return;
            }
            bool inset = name.StartsWith("Rec_") || name.StartsWith("Sh_") || name.Contains("Row");
            img.sprite = Frame(inset ? Finish.Inset : Finish.Ink);
            img.type = Image.Type.Sliced;
            img.color = inset ? Color.Lerp(Color.white,fallback,.24f) : Color.white;
        }

        internal static void Style(Button button, Image img, Text text, Color color)
        {
            bool warm = color.r > color.b && color.r > color.g;
            bool mint = color.g > color.r && color.g > color.b;
            var style = warm ? (color.g > color.b ? Finish.Wood : Finish.Coral) :
                (mint ? Finish.Mint : Finish.Water);
            if (color.r < .25f && color.g < .32f && color.b < .38f) style = Finish.Inset;
            if (color.b > .6f && color.g > .5f && color.r < .3f) style = Finish.Mint;
            if (text.text == "閉じる" || text.text == "撤去") style = Finish.Coral;
            img.sprite = Frame(style);
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            var c = button.colors;
            c.normalColor = new Color(.94f,.96f,.97f);
            c.highlightedColor = new Color(1f,.96f,.78f);
            c.selectedColor = new Color(.89f,1f,1f);
            c.pressedColor = new Color(.74f,.78f,.8f);
            c.disabledColor = new Color(.65f,.68f,.7f,.78f);
            c.colorMultiplier = 1f;
            c.fadeDuration = .065f;
            button.colors = c;
            text.font = Display;
            text.color = style == Finish.Wood || style == Finish.Mint ? Rgb(0x262236) : Rgb(0xfff6d8);
            text.raycastTarget = false;
            text.rectTransform.offsetMin = new Vector2(3,3);
            text.rectTransform.offsetMax = new Vector2(-3,-1);
        }
    }
}
