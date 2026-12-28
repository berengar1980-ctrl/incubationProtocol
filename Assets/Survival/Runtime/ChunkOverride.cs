using UnityEngine;
namespace SurvivalWorld
{
    [CreateAssetMenu(menuName="Survival/Chunk Override")]
    public sealed class ChunkOverride : ScriptableObject
    {
        public Vector2Int cell;
        public TerrainData terrain;
        public bool replaceObjects;
        public GameObject objects;
    }
}
