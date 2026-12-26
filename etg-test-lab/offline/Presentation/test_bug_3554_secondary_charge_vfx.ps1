#requires -Version 7.0
# Exercise the production receiver through both gun draws, with recording Unity/VFX boundaries.
$ErrorActionPreference = 'Stop'
$scenario = @'
            var main = Register(21, "primary");
            var off = Register(72, "secondary");
            main.DefaultModule.shootStyle = off.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Charged;
            main.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { UsesVfx=true, VfxPool=Pool() });
            var lower = Pool();
            var upper = Pool();
            off.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { UsesVfx=true, VfxPool=lower });
            off.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { UsesVfx=true, VfxPool=upper });

            var a = new EtgMultiplayerPlugin();
            a.Prepare(10);
            var descriptor = a.State.remoteGunDescriptors[1];
            descriptor.secondaryMuzzleAnchor = new Vector2(1, 2);
            var sample = a.State.remoteSecondarySamples[1];
            sample.phase = EtgMultiplayerPlugin.RemoteWeaponVisualPort.ChargePhase;
            a.State.remoteSecondarySamples[1] = sample;
            a.Draw();
            var primary = a.Charge.levels[0].clone;
            var charges = a.State.remoteChargeStates;
            P(a.Secondary.drawReady && a.Secondary.lastPhase == sample.phase, "secondary charge sample reached the drawn gun");
            P(charges.ContainsKey(~1), "drawn secondary gun did not start charge VFX");
            var secondary = charges[~1];
            var anchor = secondary.anchor;
            var first = secondary.levels[0].clone;
            P(secondary.gunId == 72 && secondary.operationId == 34 && first.live == 1 && first.visible, "first secondary level");
            P(first.anchor.parent == a.Secondary.go.transform && Near(first.anchor.localPosition.x, 3)
                && Near(first.anchor.localPosition.y, 5), "secondary barrel offset and parent");
            a.Sweep();
            a.Draw();
            N(first.spawns == 1 && primary.spawns == 1 && primary.live == 1, "duplicate draw or sweep disturbed either hand");

            BraveTime.DeltaTime = 0.25f;
            a.Draw();
            BraveTime.DeltaTime = 0;
            var second = secondary.levels[0].clone;
            P(Near(secondary.elapsed, 0.5f) && secondary.level == 1 && first.released == 1 && second.live == 1
                && second.effects[0].effects == upper.effects[0].effects, "owner charge stat advances secondary to its upper VFX");
            sample.phase = EtgMultiplayerPlugin.RemoteWeaponVisualPort.FirePhase;
            a.State.remoteSecondarySamples[1] = sample;
            a.Draw();
            N(second.released == 1 && !anchor.activeSelf && !secondary.active && primary.live == 1, "release affects only the offhand");

            sample.phase = EtgMultiplayerPlugin.RemoteWeaponVisualPort.ChargePhase;
            sample.operationId++;
            a.State.remoteSecondarySamples[1] = sample;
            a.Draw();
            P(first.live == 1 && secondary.level == 0 && Near(secondary.elapsed, 0), "new operation starts from zero");
            sample.phase = EtgMultiplayerPlugin.PhaseIdle;
            a.State.remoteSecondarySamples[1] = sample;
            a.Draw();
            N(first.live == 0 && !anchor.activeSelf && primary.live == 1, "cancel leaves primary charging");

            sample.phase = EtgMultiplayerPlugin.RemoteWeaponVisualPort.ChargePhase;
            sample.operationId++;
            a.State.remoteSecondarySamples[1] = sample;
            a.Draw();
            a.State.remoteSecondaryGunVisuals.Remove(1);
            a.Sweep();
            N(!charges.ContainsKey(~1) && first.live == 0 && anchor.destroyCalls == 1 && primary.live == 1,
                "missing secondary visual cannot borrow primary lifetime");
            a.Draw();
            var oldAnchor = charges[~1].anchor;
            a.Publish(21, 11);
            descriptor = a.State.remoteGunDescriptors[1];
            descriptor.secondaryGunId = 21;
            descriptor.secondaryCollectionHash = descriptor.collectionHash;
            sample.gunId = 21;
            sample.equipmentRevision = 11;
            sample.operationId = a.Player.remoteOperationId;
            a.State.remoteSecondarySamples[1] = sample;
            a.Draw();
            var replacement = charges[~1].levels[0].clone;
            N(first.live == 0 && oldAnchor.destroyCalls == 1 && replacement.live == 1 && replacement != primary
                && primary.spawns == 1 && primary.live == 1, "switch to identical guns and operation IDs keeps separate pools");
            a.Player.originBinding++;
            a.Sweep();
            a.Sweep();
            N(charges.Count == 0 && replacement.released == 1 && primary.released == 1, "owner change retires both hands once");

            a.Publish(21, 12);
            sample = a.State.remoteSecondarySamples[1];
            sample.phase = EtgMultiplayerPlugin.RemoteWeaponVisualPort.ChargePhase;
            a.State.remoteSecondarySamples[1] = sample;
            a.Draw();
            P(first.live == 1 && primary.live == 1, "replacement owner may charge again");
            var destroyed = a.Secondary;
            destroyed.go = null;
            a.State.remoteSecondaryGunVisuals[1] = destroyed;
            a.Sweep();
            N(!charges.ContainsKey(~1) && first.live == 0 && primary.live == 1, "destroyed gun releases only its own charge");
            a.State.remoteSecondarySamples[1] = sample;
            a.Draw();
            P(first.live == 1 && primary.live == 1, "new secondary visual rebinds after destruction");
            a.ghosts[1] = null;
            a.Draw();
            N(first.live == 0 && primary.live == 0, "missing body stops both effects before sweep");
            a.Sweep();
            a.Close();
            N(charges.Count == 0 && lower.destroyCalls == 0 && upper.destroyCalls == 0, "cleanup leaves native templates alone");
'@
& (Join-Path $PSScriptRoot '../Gameplay/test_t3_p3_w21_09.ps1') -Scenario $scenario
