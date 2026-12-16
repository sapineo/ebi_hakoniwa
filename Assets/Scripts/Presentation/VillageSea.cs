using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    internal sealed class VillageSea
    {
        readonly SpriteRenderer _surface;
        readonly Texture2D _water;
        readonly Sprite _tile;

        internal VillageSea(Transform parent)
        {
            const int width = 256, height = 128;
            var colors = new Color32[width * height];
            var random = new System.Random(714);
            for (int y = 0; y < height; ++y)
            for (int x = 0; x < width; ++x)
            {
                float band = Mathf.Sin(y * Mathf.PI / 16 + Mathf.Sin(x * Mathf.PI / 32)) +
                    .7f * Mathf.Sin((x + 2*y) * Mathf.PI / 64);
                int shade = Mathf.RoundToInt(2 * band) * 2;
                colors[y * width + x] = new Color32((byte)(43+shade), (byte)(114+shade), (byte)(145+shade), 255);
            }
            for (int i = 0; i < 180; i++)
            {
                int x = random.Next(width), y = random.Next(height);
                int size = random.Next(2,12);
                for (int j = 0; j < size; j++)
                    colors[y*width+(x+j)%width] = i%9 == 0 ? new Color32(106,181,191,255) :
                        i%3 == 0 ? new Color32(61,139,164,255) : new Color32(38,103,136,255);
            }
            _water = new Texture2D(width,height,TextureFormat.RGBA32,false) { filterMode = FilterMode.Point };
            _water.SetPixels32(colors);
            _water.Apply(false,true);
            _tile = Sprite.Create(_water, new Rect(0,0,width,height), new Vector2(.5f,.5f), 16f, 0, SpriteMeshType.FullRect);
            _surface = new GameObject("OpenSea").AddComponent<SpriteRenderer>();
            _surface.transform.SetParent(parent,false);
            _surface.sprite = _tile;
            _surface.drawMode = SpriteDrawMode.Tiled;
            _surface.sortingOrder = -30000;
        }

        internal void Sync(Camera camera, Color tint)
        {
            var p = camera.transform.position;
            float h = camera.orthographicSize;
            // Align the sheet to world-space repeats so it stays put during a pan.
            _surface.transform.position = new Vector3(Mathf.Round(p.x/16)*16, Mathf.Round(p.y/8)*8, 0);
            _surface.size = new Vector2(32*Mathf.Ceil((h*camera.aspect+9)/16),16*Mathf.Ceil((h+5)/8));
            _surface.color = tint;
        }

        internal void Dispose()
        {
            Object.Destroy(_tile);
            Object.Destroy(_water);
        }
    }
}
