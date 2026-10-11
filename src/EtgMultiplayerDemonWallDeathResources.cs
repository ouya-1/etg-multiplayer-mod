using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class DemonWallDeathResources
    {
        private readonly tk2dSpriteCollectionData sourceCollection, collection;
        private readonly Material[] authored, instances;
        private readonly tk2dSpriteCollectionData shadowSource, shadowCollection;
        private readonly Material shadowAuthored, shadowInstance;

        public DemonWallDeathResources(AIActor template)
        {
            // Reuse exact node/reference admission, without invoking death.
            new DemonWallDeathSampler(template);
            shadowSource = DemonWallDeathSampler.AuthoredShadow(template).Collection;
            shadowCollection = shadowSource.inst;
            if (shadowCollection == null || shadowCollection.materials == null || shadowCollection.materialInsts == null
                || shadowCollection.materials.Length != 2 || shadowCollection.materialInsts.Length != 2)
                throw new InvalidOperationException("DemonWall shadow material table unavailable");
            shadowAuthored = shadowCollection.materials[0]; shadowInstance = shadowCollection.materialInsts[0];
            if (!SafeShadow(0)) throw new InvalidOperationException("DemonWall shadow definition unsupported");
            sourceCollection = template.sprite.Collection;
            collection = sourceCollection.inst;
            if (collection == null || collection.materials == null || collection.materialInsts == null
                || collection.materials.Length != 2 || collection.materialInsts.Length != 2
                || collection.spriteDefinitions == null || collection.spriteDefinitions.Length == 0)
                throw new InvalidOperationException("DemonWall material table unavailable");
            authored = (Material[])collection.materials.Clone();
            instances = (Material[])collection.materialInsts.Clone();
            for (int i = 0; i < authored.Length; i++)
                if (authored[i] == null || instances[i] == null
                    || authored[i] == authored[1 - i] || instances[i] == instances[1 - i])
                    throw new InvalidOperationException("DemonWall material table ambiguous");
            for (int i = 0; i < collection.spriteDefinitions.Length; i++)
                if (!SafeDefinition(i))
                    throw new InvalidOperationException("DemonWall sprite definition unsupported: " + i);
        }

        public uint MaterialKey(int part, DemonWallDeathSampler.SpriteState state)
        {
            if (part == (int)DemonWallDeathSampler.Part.Shadow)
                return state.Present && state.Collection == shadowSource && SafeShadow(state.SpriteId)
                    && (state.Material == shadowAuthored || state.Material == shadowInstance) ? 3u : 0u;
            if (part < 0 || part >= DemonWallDeathSampler.PartCount || !state.Present
                || state.Collection != sourceCollection || state.Material == null || !SafeDefinition(state.SpriteId))
                return 0;
            for (int i = 0; i < authored.Length; i++)
                if (state.Material == authored[i] || state.Material == instances[i]) return (uint)i + 1;
            return 0;
        }

        public bool TryResolve(int part, int spriteId, uint key, out tk2dSpriteCollectionData sprites, out Material material)
        {
            sprites = null; material = null;
            if (part < 0 || part >= DemonWallDeathSampler.PartCount) return false;
            if (part != (int)DemonWallDeathSampler.Part.Shadow)
                return TryResolve(spriteId, key, out sprites, out material);
            if (key != 3 || !SafeShadow(spriteId)) return false;
            sprites = shadowCollection; material = shadowInstance;
            return true;
        }

        private bool SafeShadow(int spriteId)
        {
            if (spriteId != 0 || shadowSource == null || shadowCollection == null
                || shadowSource.inst != shadowCollection || shadowAuthored == null || shadowInstance == null
                || shadowCollection.materials == null || shadowCollection.materialInsts == null
                || shadowCollection.materials.Length != 2 || shadowCollection.materialInsts.Length != 2
                || shadowCollection.materials[0] != shadowAuthored || shadowCollection.materialInsts[0] != shadowInstance
                || shadowCollection.spriteDefinitions == null || shadowCollection.spriteDefinitions.Length == 0)
                return false;
            var definition = shadowCollection.spriteDefinitions[0];
            return definition != null && definition.name == "demonwall_shadow_001" && definition.materialId == 0
                && definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics3D
                && definition.material == shadowAuthored && definition.materialInst == shadowInstance;
        }

        public bool TryResolve(int spriteId, uint key, out tk2dSpriteCollectionData sprites, out Material material)
        {
            sprites = null; material = null;
            if (key == 0 || key > authored.Length || !SafeDefinition(spriteId)) return false;
            sprites = collection;
            material = instances[(int)key - 1];
            return material != null;
        }

        private bool SafeDefinition(int spriteId)
        {
            if (sourceCollection == null || collection == null || sourceCollection.inst != collection
                || collection.materials == null || collection.materialInsts == null
                || collection.materials.Length != authored.Length || collection.materialInsts.Length != instances.Length
                || collection.spriteDefinitions == null || spriteId < 0 || spriteId >= collection.spriteDefinitions.Length)
                return false;
            for (int i = 0; i < authored.Length; i++)
                if (authored[i] == null || instances[i] == null
                    || collection.materials[i] != authored[i] || collection.materialInsts[i] != instances[i]) return false;
            var definition = collection.spriteDefinitions[spriteId];
            if (definition == null || definition.materialId < 0 || definition.materialId >= authored.Length) return false;
            // tk2dSprite only creates a collider for Physics2D definitions. The
            // authored wall definitions use Physics3D, including their Box metadata.
            return definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics3D
                && definition.material == authored[definition.materialId]
                && definition.materialInst == instances[definition.materialId];
        }
    }
}
