using UnityEngine;
using EbiHakoniwa.Simulation;

namespace EbiHakoniwa.Presentation
{
    public sealed class VillageProjection
    {
        readonly Vector2 center;
        public int Turns { get; private set; }
        public VillageProjection(int width, int height) => center = new Vector2(width-1,height-1) * .5f;
        public void Rotate(int delta) => Turns = (Turns + delta) & 3;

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

        public Vector2 GridToWorld(Vector2 p) => IsoMath.GridToWorld(Turn(p,Turns));
        public Vector2 GridToWorld(float x,float y) => GridToWorld(new Vector2(x,y));
        public Vector2 WorldToGrid(Vector2 p) => Turn(IsoMath.WorldToGrid(p), -Turns);
        public Vector2Int WorldToGridTile(Vector2 p) => Vector2Int.RoundToInt(WorldToGrid(p));
        public int GetSortingOrder(float x,float y,int offset)
        {
            var v = Turn(new Vector2(x,y),Turns);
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
