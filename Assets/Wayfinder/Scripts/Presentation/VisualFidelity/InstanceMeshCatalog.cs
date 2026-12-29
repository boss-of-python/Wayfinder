using System;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Mesh families the LEVEL 1 instanced avenue can draw (prompt 2). One
    /// family per (part, LOD) pair so a near wall panel gets a chamfered
    /// silhouette, a lamp post gets a round pole instead of a box, and the far
    /// layer keeps a single block silhouette.
    /// </summary>
    public enum InstanceMeshKind
    {
        /// <summary>Sharp unit box — the mid layer's cheap silhouette.</summary>
        UnitBox = 0,
        /// <summary>Chamfered unit box for close-camera parts (near LOD bevels).</summary>
        RoundedBox = 1,
        /// <summary>Unit cylinder (radius 0.5, height 1) for pipes, poles and lamp posts.</summary>
        Cylinder = 2,
        /// <summary>Thin vertical strip for cables/wires.</summary>
        Strip = 3,
        /// <summary>Simplified far-layer silhouette: the plain box, drawn without bevels.</summary>
        Silhouette = 4,
    }

    /// <summary>
    /// Engine-free half of prompt 2's "the near stuff is round, the far stuff is
    /// a silhouette" rule. <see cref="InstancedScatterView"/> maps each returned
    /// kind onto a real <see cref="VisualMeshFactory"/> mesh; keeping the choice
    /// here means the LOD/bevel contract is unit-testable without a renderer.
    /// </summary>
    public static class InstanceMeshCatalog
    {
        /// <summary>
        /// Picks the mesh family for one placement. Rules, in order:
        /// far LOD always degrades to a silhouette; round parts (pipes, lamp
        /// posts, wires) always keep their round/strip profile; near parts with
        /// <see cref="InstancePlacement.RoundedEdges"/> get the chamfered box;
        /// everything else is the plain box.
        /// </summary>
        public static InstanceMeshKind Select(InstancePart part, InstanceLod lod, bool roundedEdges)
        {
            if (lod == InstanceLod.Far) return InstanceMeshKind.Silhouette;
            switch (part)
            {
                case InstancePart.Pipe:
                case InstancePart.LampPole:
                    return InstanceMeshKind.Cylinder;
                case InstancePart.WireSegment:
                    return InstanceMeshKind.Strip;
            }
            if (lod == InstanceLod.Near && roundedEdges) return InstanceMeshKind.RoundedBox;
            if (lod == InstanceLod.Near && IsCloseDetail(part)) return InstanceMeshKind.RoundedBox;
            return InstanceMeshKind.UnitBox;
        }

        /// <summary>Parts the player drives past at arm's length: they keep a
        /// bevel even if the plan did not stamp the rounded flag.</summary>
        static bool IsCloseDetail(InstancePart part)
        {
            switch (part)
            {
                case InstancePart.DoorPanel:
                case InstancePart.WindowFrame:
                case InstancePart.Ledge:
                case InstancePart.Balcony:
                case InstancePart.SignPanel:
                case InstancePart.Cornice:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Every (part, LOD, rounded) combination the plan can emit —
        /// used by the EditMode test to prove no combination maps to nothing.</summary>
        public static InstanceMeshKind[] SelectAll()
        {
            var parts = (InstancePart[])Enum.GetValues(typeof(InstancePart));
            var lods = (InstanceLod[])Enum.GetValues(typeof(InstanceLod));
            var kinds = new InstanceMeshKind[parts.Length * lods.Length * 2];
            int index = 0;
            for (int p = 0; p < parts.Length; p++)
            for (int l = 0; l < lods.Length; l++)
            for (int r = 0; r < 2; r++)
                kinds[index++] = Select(parts[p], lods[l], r == 1);
            return kinds;
        }
    }

    /// <summary>
    /// Packs one instanced batch identity — (part, LOD, emissive-lit, bevel) —
    /// into the int key <see cref="InstancedScatterView"/> groups draws by, and
    /// unpacks it back. Pure integer logic so the batch/mesh mapping is covered
    /// by the headless suite instead of by eyeballing a screenshot.
    /// </summary>
    public static class InstanceBatchKey
    {
        public const int LodCount = 3;

        public static int Pack(InstancePart part, InstanceLod lod, bool emissiveLit, bool roundedEdges)
        {
            int key = (int)part;
            key = key * LodCount + (int)lod;
            key = key * 2 + (emissiveLit ? 1 : 0);
            key = key * 2 + (roundedEdges ? 1 : 0);
            return key;
        }

        public static void Unpack(int key, out InstancePart part, out InstanceLod lod,
            out bool emissiveLit, out bool roundedEdges)
        {
            roundedEdges = (key & 1) == 1;
            key >>= 1;
            emissiveLit = (key & 1) == 1;
            key >>= 1;
            lod = (InstanceLod)(key % LodCount);
            part = (InstancePart)(key / LodCount);
        }

        /// <summary>Mesh family for a packed key (see <see cref="InstanceMeshCatalog"/>).</summary>
        public static InstanceMeshKind MeshFor(int key)
        {
            Unpack(key, out var part, out var lod, out _, out bool rounded);
            return InstanceMeshCatalog.Select(part, lod, rounded);
        }
    }
}
