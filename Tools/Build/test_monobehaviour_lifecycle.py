#!/usr/bin/env python3
"""Tests for the MonoBehaviour lifecycle gate (Tools/Build/monobehaviour_lifecycle_check.py).

The gate exists because a real Unity cloud build (PR #44, run 52521005882) threw
`CreateImpl is not allowed to be called from a MonoBehaviour constructor` for a
field initializer the headless suite could not see.
"""

from __future__ import annotations

import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import monobehaviour_lifecycle_check as gate  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


class MonoBehaviourLifecycleGateTests(unittest.TestCase):
    def test_flags_field_initializer_in_monobehaviour(self):
        source = """
namespace Example
{
    public sealed class ConeView : MonoBehaviour
    {
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
        Material _material;
    }
}
"""
        findings = gate.scan_source(source, "ConeView.cs")
        self.assertEqual(1, len(findings))
        self.assertEqual("ConeView", findings[0].class_name)
        self.assertIn("new MaterialPropertyBlock()", findings[0].text)

    def test_allows_creation_inside_methods_and_static_caches(self):
        source = """
namespace Example
{
    public sealed class Fine : MonoBehaviour
    {
        static Mesh _sharedMesh;
        Material _material;

        void Awake()
        {
            _material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _sharedMesh = new Mesh();
        }
    }
}
"""
        self.assertEqual([], gate.scan_source(source, "Fine.cs"))

    def test_allows_expression_bodied_property_that_creates_lazily(self):
        source = """
namespace Example
{
    public sealed class ConeView : MonoBehaviour
    {
        MaterialPropertyBlock _properties;

        MaterialPropertyBlock Properties() => _properties ??= new MaterialPropertyBlock();
    }
}
"""
        self.assertEqual([], gate.scan_source(source, "ConeView.cs"))

    def test_ignores_plain_classes(self):
        # MapTextureBinding is a plain IDisposable that legitimately owns a Texture2D.
        source = """
namespace Example
{
    public sealed class MapTextureBinding : IDisposable
    {
        public Texture2D Texture { get; private set; }

        public MapTextureBinding()
        {
            Texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        }
    }
}
"""
        self.assertEqual([], gate.scan_source(source, "MapTextureBinding.cs"))

    def test_flags_scriptable_object_field_and_brace_next_line(self):
        source = """
public class Palette : ScriptableObject
{
    private Mesh _preview = new Mesh();
}
"""
        findings = gate.scan_source(source, "Palette.cs")
        self.assertEqual(1, len(findings))
        self.assertEqual("Palette", findings[0].class_name)

    def test_repository_tree_is_clean(self):
        findings = gate.scan_tree()
        self.assertEqual(
            [], findings,
            "Unity forbids engine objects in component field initializers; move them to Awake/Start:\n  "
            + "\n  ".join(f.render() for f in findings))

    def test_volumetric_cone_view_allocates_properties_lazily(self):
        # Regression for the exception the cloud build reported: the field is
        # declared without an initializer and created on first draw.
        path = os.path.join(ROOT, "Assets/Wayfinder/Scripts/Presentation/VisualFidelity/VolumetricConeView.cs")
        with open(path) as handle:
            source = handle.read()
        self.assertNotIn("new MaterialPropertyBlock()", source.split("MaterialPropertyBlock Properties()")[0])
        self.assertIn("MaterialPropertyBlock Properties()", source)


if __name__ == "__main__":
    unittest.main()
