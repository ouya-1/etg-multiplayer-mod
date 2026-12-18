using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Never publish a partly received catalog. The decoded chunk lists live only
    // in this receiver; its caller sees the installed fingerprint, not the assembly.
    internal sealed class ProjectileCatalogAssemblyCore
    {
        private sealed class CatalogAssembly
        {
            internal readonly ushort floor;
            internal readonly uint fingerprint;
            internal readonly int parts, totalEntries;
            internal readonly Dictionary<int, List<ProjectileDescriptorWire2>> chunks =
                new Dictionary<int, List<ProjectileDescriptorWire2>>();

            internal CatalogAssembly(ushort floor, uint fingerprint, int parts, int totalEntries)
            {
                this.floor = floor;
                this.fingerprint = fingerprint;
                this.parts = parts;
                this.totalEntries = totalEntries;
            }
        }

        internal enum ChunkResult { Pending, MissingPart, FingerprintMismatch, Installed }

        private uint descriptorCatalogFingerprint;
        private CatalogAssembly catalogAssembly;

        internal uint Fingerprint { get { return descriptorCatalogFingerprint; } }

        internal void PublishCatalog(List<ProjectileDescriptorWire2> catalog)
        {
            descriptorCatalogFingerprint = ProjectileDescriptorCatalog.Fingerprint(catalog);
        }

        internal ChunkResult ReceiveChunk(ushort floor, int part, int parts, int totalEntries, uint fingerprint,
            List<ProjectileDescriptorWire2> entries, List<ProjectileDescriptorWire2> installed)
        {
            if (catalogAssembly == null || catalogAssembly.floor != floor || catalogAssembly.fingerprint != fingerprint
                || catalogAssembly.parts != parts || catalogAssembly.totalEntries != totalEntries)
                catalogAssembly = new CatalogAssembly(floor, fingerprint, parts, totalEntries);

            catalogAssembly.chunks[part] = entries;
            if (catalogAssembly.chunks.Count != parts) return ChunkResult.Pending;
            List<ProjectileDescriptorWire2> assembled = new List<ProjectileDescriptorWire2>();
            for (int i = 0; i < parts; i++)
            {
                List<ProjectileDescriptorWire2> chunk;
                if (!catalogAssembly.chunks.TryGetValue(i, out chunk)) return ChunkResult.MissingPart;
                assembled.AddRange(chunk);
            }
            if (assembled.Count != totalEntries || ProjectileDescriptorCatalog.Fingerprint(assembled) != fingerprint)
                return ChunkResult.FingerprintMismatch;
            installed.Clear();
            installed.AddRange(assembled);
            ProjectileDescriptorCatalog.Sort(installed);
            descriptorCatalogFingerprint = fingerprint;
            return ChunkResult.Installed;
        }

        internal void ReleaseAssembly()
        {
            catalogAssembly = null;
        }

        internal void ResetFloor()
        {
            descriptorCatalogFingerprint = 0u;
            catalogAssembly = null;
        }
    }
}
