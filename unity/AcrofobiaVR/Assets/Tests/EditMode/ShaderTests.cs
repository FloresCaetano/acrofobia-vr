using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Acrofobia.Tests
{
    /// <summary>The project's own shaders must compile for the editor's graphics API.</summary>
    public sealed class ShaderTests
    {
        [TestCase("Acrofobia/Water")]
        [TestCase("Acrofobia/TerrainTriplanar")]
        [TestCase("Acrofobia/Veil")]
        public void CustomShader_CompilesWithoutErrors(string name)
        {
            var shader = Shader.Find(name);
            Assert.That(shader, Is.Not.Null, $"Shader '{name}' not found.");

            var errors = ShaderUtil.GetShaderMessages(shader)
                .Where(message => message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                .Select(message => $"{message.file}:{message.line} {message.message}")
                .ToArray();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
            Assert.That(shader.isSupported, Is.True, $"Shader '{name}' is not supported on this GPU.");
        }
    }
}
