namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Meshes for "Hidden/Internal-Colored", which multiplies by the vertex colour. The built-in shapes have none, and what
    /// is read then depends on what was drawn before: a shape was sometimes invisible (ADR-616).
    /// </summary>
    internal static class WhiteVertexMesh
    {
        /// <summary>A copy of a readable mesh with white vertices. The caller destroys it.</summary>
        public static UnityEngine.Mesh CopyOf(UnityEngine.Mesh source)
        {
            var mesh = UnityEngine.Object.Instantiate(source);
            var colors = new UnityEngine.Color32[mesh.vertexCount];
            for (var i = 0; i < colors.Length; i++)
            {
                colors[i] = new UnityEngine.Color32(255, 255, 255, 255);
            }

            mesh.colors32 = colors;
            return mesh;
        }
    }
}
