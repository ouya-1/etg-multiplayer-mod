using System;

namespace EtgMultiplayer
{
    // F6: the old long-folding key (owner ×397^n + …) made distinct template
    // tuples compare equal - key(1,400,1,0,0) == key(2,3,1,0,0) - so the dead
    // owner bullet cache could hand a late projectile another enemy's prefab.
    // The tuple itself is the identity; GetHashCode stays a hash and the
    // dictionary separates identities by field equality.
    public struct ProjectileTemplateKey : IEquatable<ProjectileTemplateKey>
    {
        public readonly int Owner;
        public readonly ushort Template;
        public readonly byte Kind;
        public readonly byte Module;
        public readonly byte Variant;

        public ProjectileTemplateKey(int owner, ushort template, byte kind, byte module, byte variant)
        {
            Owner = owner;
            Template = template;
            Kind = kind;
            Module = module;
            Variant = variant;
        }

        public bool Equals(ProjectileTemplateKey other)
        {
            return Owner == other.Owner && Template == other.Template
                && Kind == other.Kind && Module == other.Module && Variant == other.Variant;
        }

        public override bool Equals(object obj)
        {
            return obj is ProjectileTemplateKey && Equals((ProjectileTemplateKey)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Owner;
                hash = hash * 397 + Template;
                hash = hash * 397 + Kind;
                hash = hash * 397 + Module;
                hash = hash * 397 + Variant;
                return hash;
            }
        }

        public override string ToString()
        {
            return "owner=" + Owner + " template=" + Template + " kind=" + Kind
                + " module=" + Module + " variant=" + Variant;
        }
    }
}
