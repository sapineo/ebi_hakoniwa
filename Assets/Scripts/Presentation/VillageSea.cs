using UnityEngine;
using EbiHakoniwa.Simulation;

namespace EbiHakoniwa.Presentation
{
    internal sealed class VillageSea
    {
        readonly Transform _pivot;
        readonly SpriteRenderer _surface, _shallows;
        readonly Texture2D _water;
        readonly Sprite _tile, _coast;

        internal VillageSea(Transform rotor, int columns, int rows)
        {
            _pivot = new GameObject("SeaPivot").transform;
            _pivot.SetParent(rotor,false);
            const int width = 256, height = 128;
            var colors = new Color32[width * height];
            var random = new System.Random(714);
            for (int y = 0; y < height; ++y)
            for (int x = 0; x < width; ++x)
            {
                float band = Mathf.Sin(y * Mathf.PI / 16 + Mathf.Sin(x * Mathf.PI / 32)) +
                    .7f * Mathf.Sin((x + 2*y) * Mathf.PI / 64);
                int shade = Mathf.RoundToInt(2 * band) * 2;
                colors[y * width + x] = new Color32((byte)(53+shade), (byte)(135+shade), (byte)(181+shade), 255);
            }
            for (int i = 0; i < 180; i++)
            {
                int x = random.Next(width), y = random.Next(height);
                int size = random.Next(2,12);
                for (int j = 0; j < size; j++)
                    colors[y*width+(x+j)%width] = i%9 == 0 ? new Color32(135,205,225,255) :
                        i%3 == 0 ? new Color32(77,158,197,255) : new Color32(46,125,170,255);
            }
            _water = new Texture2D(width,height,TextureFormat.RGBA32,false) { filterMode = FilterMode.Point };
            _water.SetPixels32(colors);
            _water.Apply(false,true);
            _tile = Sprite.Create(_water, new Rect(0,0,width,height), new Vector2(.5f,.5f), 16f, 0, SpriteMeshType.FullRect);
            _surface = new GameObject("OpenSea").AddComponent<SpriteRenderer>();
            _surface.transform.SetParent(_pivot,false);
            _surface.transform.localScale = new Vector3(1,2,1);
            _surface.sprite = _tile;
            _surface.drawMode = SpriteDrawMode.Tiled;
            _surface.sortingOrder = -30000;
            _shallows = new GameObject("Shallows").AddComponent<SpriteRenderer>();
            _shallows.transform.SetParent(_pivot,false);
            _shallows.sortingOrder = -29999;
            _shallows.sprite = _coast = Coast(columns,rows);
        }

        // Draw shallow water in the same uncompressed isometric plane as the island.
        private static Sprite Coast(int columns,int rows)
        {
            const int ppu = 8;
            int side = (Mathf.Max(columns,rows)+18)*ppu;
            var pixels = new Color32[side*side];
            var random = new System.Random(717);
            for (int y=0;y<side;y++)
            for (int x=0;x<side;x++)
            {
                float u = (x+.5f-side*.5f)/ppu;
                float v = (y+.5f-side*.5f)/ppu;
                float edge = Mathf.Max(Mathf.Abs(u-v)-columns*.5f,Mathf.Abs(u+v)-rows*.5f);
                if (edge < -WorldMap.CoastWidth - 1 || edge > 8) continue;
                float ripple = .24f * Mathf.Sin(u*3f+v) + .12f * Mathf.Sin(v*5f);
                float depth = Mathf.Clamp01((edge + ripple + 2f)/9f);
                int alpha = Mathf.RoundToInt(232 * (1f-Mathf.SmoothStep(0,1,depth)));
                bool foam = Mathf.Abs(edge+ripple) < .13f || random.Next(100) < 2;
                pixels[y*side+x] = foam ? new Color32(184,249,249,(byte)alpha)
                    : new Color32(73,195,231,(byte)alpha);
            }
            var tex = new Texture2D(side,side,TextureFormat.RGBA32,false) { filterMode = FilterMode.Point };
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            return Sprite.Create(tex, new Rect(0,0,side,side), new Vector2(.5f,.5f), ppu, 0, SpriteMeshType.FullRect);
        }

        internal void SetQuarterTurn(int turns) =>
            _pivot.localRotation = Quaternion.Euler(0,0,-90*turns);

        internal void Sync(Camera camera, Color tint)
        {
            var p = _pivot.InverseTransformPoint(camera.transform.position);
            float radius = camera.orthographicSize * Mathf.Sqrt(camera.aspect*camera.aspect + 4f);
            // Snap in complete texture repeats. The local Y scale cancels the plane compression.
            _surface.transform.localPosition = new Vector3(Mathf.Round(p.x/16)*16, Mathf.Round(p.y/16)*16, 0);
            float span = 32*Mathf.Ceil((radius+9)/16);
            _surface.size = new Vector2(span,span*.5f);
            _surface.color = _shallows.color = tint;
        }

        internal void Dispose()
        {
            Object.Destroy(_coast.texture);
            Object.Destroy(_coast);
            Object.Destroy(_tile);
            Object.Destroy(_water);
        }
    }
}
