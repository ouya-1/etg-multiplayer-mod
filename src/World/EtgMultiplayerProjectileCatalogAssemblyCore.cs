using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Never publish a partly received catalog. The decoded chunk lists live only
        // in this receiver; its callers see the installed fingerprint, not the assembly.
        private sealed class ProjectileCatalogAssemblyCore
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

            private uint descriptorCatalogFingerprint;
            private CatalogAssembly catalogAssembly;

            internal uint Fingerprint { get { return descriptorCatalogFingerprint; } }

            internal void PublishCatalog(List<ProjectileDescriptorWire2> catalog)
            {
                descriptorCatalogFingerprint = ProjectileDescriptorCatalog.Fingerprint(catalog);
            }

            internal void ReceiveChunk(EtgMultiplayerPlugin owner, byte[] packet)
            {
                ushort floor;
                int part, parts, totalEntries;
                uint fingerprint;
                List<ProjectileDescriptorWire2> entries;
                ProjectileDescriptorCatalog.CatalogError error;
                if (!ProjectileDescriptorCatalog.ValidateCatalogChunk(packet, ProtocolRevision, out floor, out part,
                    out parts, out totalEntries, out fingerprint, out entries, out error))
                {
                    owner.catalogRejects++;
                    return;
                }
                if (floor != (ushort)owner.myFloor || totalEntries > ProjectileDescriptorCatalog.MaxCatalogEntries)
                {
                    owner.catalogRejects++;
                    return;
                }
                owner.catalogChunksReceived++;
                if (catalogAssembly == null || catalogAssembly.floor != floor || catalogAssembly.fingerprint != fingerprint
                    || catalogAssembly.parts != parts || catalogAssembly.totalEntries != totalEntries)
                    catalogAssembly = new CatalogAssembly(floor, fingerprint, parts, totalEntries);

                catalogAssembly.chunks[part] = entries;
                if (catalogAssembly.chunks.Count != parts) return;
                List<ProjectileDescriptorWire2> assembled = new List<ProjectileDescriptorWire2>();
                for (int i = 0; i < parts; i++)
                {
                    List<ProjectileDescriptorWire2> chunk;
                    if (!catalogAssembly.chunks.TryGetValue(i, out chunk)) { owner.catalogRejects++; return; }
                    assembled.AddRange(chunk);
                }
                if (assembled.Count != totalEntries || ProjectileDescriptorCatalog.Fingerprint(assembled) != fingerprint)
                {
                    owner.catalogRejects++;
                    catalogAssembly = null;
                    owner.RequestTemplateCatalog("fingerprint-mismatch");
                    return;
                }
                owner.descriptorCatalog.Clear();
                owner.descriptorCatalog.AddRange(assembled);
                ProjectileDescriptorCatalog.Sort(owner.descriptorCatalog);
                descriptorCatalogFingerprint = fingerprint;
                owner.worldCache.catalogInstalls++;
                catalogAssembly = null;
            }

            internal void ResetFloor()
            {
                descriptorCatalogFingerprint = 0u;
                catalogAssembly = null;
            }
        }
    }
}
