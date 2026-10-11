using System;
using System.Collections.Generic;

public class DebrisObject : UnityEngine.Object
{
    public PickupObject pickup;
    public T[] GetComponentsInChildren<T>(bool inactive) where T : class
    { return pickup == null ? new T[0] : new T[] { pickup as T }; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static NpcRewardOrigin ReceiptOrigin()
        {
            Fresh();
            PlayerController p = Player(new Gun(81), new Gun(82));
            GunberMuncherController m = new GunberMuncherController();
            m.TossPlayerEquippedGun(p); m.IsProcessing = false; m.TossPlayerEquippedGun(p);
            NpcRewardOrigin origin = Reward(m, m.DoReward(p), p);
            origin.requestedId = 83;
            origin.pickup = new Gun(84);
            origin.debris = new DebrisObject { pickup = origin.pickup };
            Instance.RecordNpcContributionReward(origin);
            return origin;
        }

        private static void TestNpcRewardReceipt()
        {
            NpcRewardOrigin origin = ReceiptOrigin();
            Check(Record().rewardEvidence == NpcRewardEvidence.Observed && Record().rewardEquipment == null,
                "clone observation is not a successful native return");
            ((Gun)origin.pickup).ammo = 9;
            Instance.CompleteNpcContributionReward(origin, origin.debris, null);
            Check(Record().rewardEvidence == NpcRewardEvidence.Returned && Record().rewardEquipment != null
                && Record().rewardEquipment.state.pickupId == 84 && Record().rewardEquipment.state.ammo == 9,
                "native return saves actual postprocessing result equipment not requested prefab");
            Check(Instance.saved.npcContributions.Count == 2
                && Instance.saved.npcContributions.TrueForAll(entry => entry.rewardEvidence == NpcRewardEvidence.Returned
                    && entry.operation == origin.operation && entry.rewardEquipment.state.ammo == 9),
                "two contributions persist one consistent result operation");
            ((Gun)origin.pickup).ammo = 44;
            Check(Record().rewardEquipment.state.ammo == 9
                && Instance.saved.npcContributions[0].rewardEquipment.state.ammo == 9,
                "result receipt does not alias mutable native gun state");
            ClientRecoveryJournal j = Instance.saved;
            Instance.RestoreNpcContributions(j);
            Check(Record().rewardEquipment.state.ammo == 9 && Record().reward == null && Record().payment == null
                && Instance.npcContributionRoutines.Count == 0,
                "restored result snapshot has no runtime claim or spawn authority");
            CheckpointPlayer cp = FixtureCheckpoint(j).players[0];
            CheckpointPlayer decoded = DecodeCheckpointPlayer(EncodeCheckpointPlayer(cp));
            Check(decoded != null && decoded.npcContributions[0].rewardEquipment.state.ammo == 9,
                "actual checkpoint player codec preserves complete result receipt");

            origin = ReceiptOrigin();
            Instance.CompleteNpcContributionReward(origin, new DebrisObject { pickup = origin.pickup }, null);
            Check(Record().rewardEvidence == NpcRewardEvidence.Uncertain && Record().rewardEquipment == null,
                "foreign replacement debris cannot certify observed result");
            origin = ReceiptOrigin(); origin.debris.pickup = new Gun(84);
            Instance.CompleteNpcContributionReward(origin, origin.debris, null);
            Check(Record().rewardEvidence == NpcRewardEvidence.Uncertain,
                "same-ID child is not the exact observed reward");
            origin = ReceiptOrigin();
            Instance.CompleteNpcContributionReward(origin, null, null);
            Check(Record().rewardEvidence == NpcRewardEvidence.Uncertain, "null native result is uncertain");
            origin = ReceiptOrigin();
            UnityEngine.Object.Destroy(origin.pickup);
            Instance.CompleteNpcContributionReward(origin, origin.debris, null);
            Check(Record().rewardEvidence == NpcRewardEvidence.Uncertain, "destroyed observed gun is not returned evidence");
            origin = ReceiptOrigin();
            Instance.CompleteNpcContributionReward(origin, origin.debris, new ApplicationException("native failure"));
            Check(Instance.saved.npcContributions.TrueForAll(entry => entry.rewardEvidence == NpcRewardEvidence.Uncertain),
                "native exception retains observed identity but never a successful outcome");
            origin = ReceiptOrigin(); ((Gun)origin.pickup).ammo = -1;
            Instance.CompleteNpcContributionReward(origin, origin.debris, null);
            Check(Record().rewardEvidence == NpcRewardEvidence.Uncertain, "result serialization failure is not returned evidence");
            origin = ReceiptOrigin();
            Instance.capturingEquipment = delegate { Instance.receiptCurrent = false; };
            Instance.CompleteNpcContributionReward(origin, origin.debris, null);
            Instance.capturingEquipment = null;
            Check(Record().rewardEvidence == NpcRewardEvidence.Uncertain, "reentrant serialization context change cannot certify result");

            origin = ReceiptOrigin();
            Instance.CompleteNpcContributionReward(origin, origin.debris, null);
            int firstAmmo = Record().rewardEquipment == null ? -1 : Record().rewardEquipment.state.ammo;
            origin.pickup = new Gun(85);
            bool duplicateRejected = Fails(delegate { Instance.RecordNpcContributionReward(origin); });
            Check(duplicateRejected && Record().rewardId == 84 && Record().rewardEquipment != null
                && Record().rewardEquipment.state.ammo == firstAmmo && Record().rewardEvidence == NpcRewardEvidence.Uncertain,
                "second result conflicts without replacing first exact equipment snapshot");

            origin = ReceiptOrigin(); Instance.writeFails = true;
            Instance.CompleteNpcContributionReward(origin, origin.debris, null);
            Check(Record().rewardEvidence == NpcRewardEvidence.Returned
                && Instance.saved.npcContributions[0].rewardEvidence == NpcRewardEvidence.Observed,
                "failed write preserves runtime result while disk remains weaker observation");
            Instance.writeFails = false; Instance.FlushNpcRewardReceipt(new Gun(84));
            Check(Instance.saved.npcContributions[0].rewardEvidence == NpcRewardEvidence.Observed,
                "same-ID unrelated ground event does not flush another receipt");
            Instance.FlushNpcRewardReceipt(origin.pickup);
            Check(Instance.saved.npcContributions[0].rewardEvidence == NpcRewardEvidence.Returned,
                "exact ground event retries deferred receipt write before escrow disposition");

            j = Instance.saved;
            NpcContribution r = j.npcContributions[0];
            r.rewardEquipment.state.pickupId++;
            Check(Fails(delegate { EncodeClientJournal(j); }), "result payload identity mismatch rejected");
            r.rewardEquipment.state.pickupId--;
            r.rewardEvidence = NpcRewardEvidence.None;
            Check(Fails(delegate { EncodeClientJournal(j); }), "none state cannot carry result identity or equipment");
            r.rewardEvidence = NpcRewardEvidence.Returned;
            RecoveryEquipment equipment = r.rewardEquipment; r.rewardEquipment = null;
            Check(Fails(delegate { EncodeClientJournal(j); }), "returned state requires complete equipment");
            r.rewardEquipment = equipment;
            r.rewardEvidence = (NpcRewardEvidence)255;
            Check(Fails(delegate { EncodeClientJournal(j); }), "unknown reward state rejected");
            r.rewardEvidence = NpcRewardEvidence.Returned;
            j.npcContributions[1].rewardEquipment.state.ammo++;
            Check(Fails(delegate { EncodeClientJournal(j); }), "operation result divergence across contributions rejected");
        }
    }
}
