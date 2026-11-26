using UnityEngine;

namespace Terraforge.Rendering
{
    public static class ShaderIds
    {
        /// <summary>Vertical exaggeration. Display and picking only; analysis never reads it (PLAN.md §2).</summary>
        public static readonly int Exaggeration = Shader.PropertyToID("_TF_Exaggeration");
        public static readonly int SlopeTex = Shader.PropertyToID("_TF_SlopeTex");
        public static readonly int GradientTex = Shader.PropertyToID("_TF_GradientTex");
    }
}
