namespace EtgMultiplayer
{
    internal sealed class PersonalLootTemplateCountersCore
    {
        private int personalLootSequence;
        private long personalLootTemplateDrops;

        internal long TemplateDrops { get { return personalLootTemplateDrops; } }

        internal int NextSequence() { return ++personalLootSequence; }
        internal void RecordTemplateDrop() { personalLootTemplateDrops++; }
        internal void ResetWorldSequence() { personalLootSequence = 0; }
    }
}
