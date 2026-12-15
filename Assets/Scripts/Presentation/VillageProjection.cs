using UnityEngine;
using EbiHakoniwa.Simulation;

namespace EbiHakoniwa.Presentation
{
    public sealed class VillageProjection
    {
        readonly Vector2 center;
        public int Turns { get; private set; }
        public VillageProjection(int width, int height) => center = new Vector2(width-1,height-1) * .5f;
        public Vector2 WorldCenter => IsoMath.GridToWorld(center);
        public float OffsetDegrees { get; private set; }
        private float sine, cosine = 1f;

        public void SetTurnOffset(float degrees)
        {
            OffsetDegrees = degrees;
            sine = Mathf.Sin(degrees * Mathf.Deg2Rad);
            cosine = Mathf.Cos(degrees * Mathf.Deg2Rad);
        }

        public void Rotate(int delta)
        {
            Turns = (Turns + delta) & 3;
            SetTurnOffset(0);
        }

        Vector2 Interpolate(Vector2 point, float sin)
        {
            if (OffsetDegrees == 0) return point;
            var d = point - center;
            return center + new Vector2(d.x*cosine - d.y*sin, d.x*sin + d.y*cosine);
        }

        Vector2 View(Vector2 p) => Interpolate(Turn(p,Turns),sine);
        public Vector2 Bearing(Vector2 direction) => GridToWorld(center + direction) - WorldCenter;

        Vector2 Turn(Vector2 p, int turns)
        {
            var d = p - center;
            return (turns & 3) switch {
                1 => center + new Vector2(-d.y,d.x),
                2 => center - d,
                3 => center + new Vector2(d.y,-d.x),
                _ => p
            };
        }

        public Vector2 GridToWorld(Vector2 p) => IsoMath.GridToWorld(View(p));
        public Vector2 GridToWorld(float x,float y) => GridToWorld(new Vector2(x,y));
        public Vector2 WorldToGrid(Vector2 p) => Turn(Interpolate(IsoMath.WorldToGrid(p),-sine), -Turns);
        public Vector2Int WorldToGridTile(Vector2 p) => Vector2Int.RoundToInt(WorldToGrid(p));
        public int GetSortingOrder(float x,float y,int offset)
        {
            var v = View(new Vector2(x,y));
            return IsoMath.GetSortingOrder(v.x,v.y,offset);
        }
        public int Mask(int mask) => ((mask << Turns) | (mask >> (4-Turns))) & 15;

        static readonly IsoDirection[] Next = {
            IsoDirection.NW,IsoDirection.SW,IsoDirection.NE,IsoDirection.SE,
            IsoDirection.W,IsoDirection.S,IsoDirection.E,IsoDirection.N
        };
        public IsoDirection Facing(IsoDirection direction)
        {
            for (int i=0;i<Turns;i++) direction = Next[(int)direction];
            return direction;
        }
    }
}
