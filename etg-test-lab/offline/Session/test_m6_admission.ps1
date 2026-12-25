#requires -Version 7.0
# Actual 409 sources against the working tree. In-memory C# 5, no transport or game.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $PSScriptRoot '../../support/admission_samples.ps1')
$env:GIT_NO_LAZY_FETCH = '1'
$src = Join-Path $repo 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
function Resolve-Source([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $src, found $($found.Count)" }
    $found[0].FullName
}
# Keep 409 git paths intact; only the working tree follows the leaf name.
function Source($path) {
    if ($generation -ge 410) {
        $live = Resolve-Source ([IO.Path]::GetFileName($path))
        if ($sample -eq 'Current') { return [IO.File]::ReadAllText($live) }
        $path = [IO.Path]::GetRelativePath((Resolve-Path $repo).Path,$live).Replace('\','/')
    }
    $revision = $admissionHistory[$sample]
    $lines = git --no-optional-locks -C $repo show --no-ext-diff --no-textconv "$($revision):$path"
    if ($LASTEXITCODE) { throw "Missing baseline: $revision $path" }
    $lines -join [Environment]::NewLine
}
function One($text,$regex) {
    $hits = [regex]::Matches($text, '(?ms)' + $regex)
    if ($hits.Count -ne 1) { throw "Expected one match for $regex, got $($hits.Count)" }
    $hits[0].Value
}
function Method($text,$name) {
    One $text ('^        private (?:static )?[\w\[\]]+ ' + $name + '\(.*?^        \}')
}
function Constants($text,$names) {
    foreach ($name in $names.Split(' ')) {
        One $text ('^        (?:public|private|internal) const \w+ ' + $name + ' = [^;]+;')
    }
}

$code = "using System; using System.Collections.Generic; using System.Runtime.InteropServices;" + [Environment]::NewLine
foreach ($sample in $admissionSamples) {
    $generation = if ($sample -eq 'Current') { $currentGeneration } else { [int]$sample }
    $protocol = Source 'src/Networking/EtgMultiplayerProtocol.cs'
    $id = Source 'src/Session/EtgMultiplayerIdentity.cs'
    $session = Source 'src/Session/EtgMultiplayerSession.cs'
    $identityAccess = if ($generation -ge 410) { Source 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs' } else { $id }
    $runtime = Source 'src/Runtime/EtgMultiplayerMod.cs'
    $manifest = Source 'src/Gameplay/Combat/EtgMultiplayerProjectileDescriptor.cs'
    $dispatch = Source 'src/Networking/EtgMultiplayerPacketSession.cs'
    if (!$dispatch.Contains('TeamEntryWire.Valid(PacketInput.Exact(data, offset, length), ProtocolRevision)')) {
        throw 'SlotAssign gate not wired'
    }
    $code += @(
        "namespace M$sample {"
        foreach ($path in 'Networking/EtgMultiplayerTeamEntryWire','Networking/EtgMultiplayerProjectileWire',
            'Gameplay/ItemsAndOther/EtgMultiplayerCompatCatalogHello') {
            One (Source "src/$path.cs") '^    (?:public|internal) static class \w+.*?^    \}'
        }
        'static class WireProtocol {'
        Constants $protocol 'Revision CompatibilityRevision'
        if ($generation -ge 410) { Constants $protocol 'BasePacketSize' }
        '} static class ContentManifest {'
        Constants $manifest 'HelloFingerprintOffset HelloAttemptOffset HelloCompatibilityOffset HelloSize'
        '}'
        if ($generation -ge 410) {
            $owner = One (Source 'src/Session/EtgMultiplayerWireSessionAdmissionIdentityCore.cs') '^    internal static class WireSessionAdmissionIdentityCore\b.*?^    \}'
            # Keep the original counter/mutator checks, but compile the whole production owner.
            $null = One $owner '^            private long contentManifestRejections;'
            $null = One $owner '^            private long protocolMismatchRejects;'
            foreach ($reject in 'RejectProtocolMismatch','RejectContentManifest') { $null = One $owner ("^            internal void $reject" + '\(\) \{[^}]+\}') }
            $owner
        }
        'public class Gate {'
        if ($generation -ge 410) {
            One $identityAccess '^        private readonly WireSessionAdmissionIdentityCore\.State wireAdmission = new WireSessionAdmissionIdentityCore\.State\(\);'
        }
        Constants $id 'MsgHello HelloRequesterBoundBlankAck ProtocolRevision'
        Constants $runtime 'Magic PacketSize MsgSlotAssign'
        Constants $session 'MsgReject RejectReasonProtocol RejectReasonContentManifest HelloBoundVisualPages BoundSessionLayoutMask'
        One $id '^        \[StructLayout\(LayoutKind.Explicit\)\].*?(?:private|internal) struct IdentityWireBits.*?^        \}'
        if ($generation -ge 411) {
            $mesh = Source 'src/Presentation/EtgMultiplayerPlayerMeshes.cs'
            One $mesh '^        private sealed class PlayerMeshIdCursorCore\b.*?^        \}'
            One $mesh '^        private readonly PlayerMeshIdCursorCore playerMeshIdCursor = [^;]+;'
        }
        Method $runtime BuildPacket
        Method $runtime WritePacketHeader
        Method $session StampSessionOffer
        Method $session HandleSessionHello
        Method $session TryAdmitSlotAssignment
        # Keep the packet construction and all release checks through the identity gate.
        if ($generation -ge 410) {
            function Adapt-IdentityPort([string]$text) {
                # The offline Gate itself supplies the live port's boundary values.
                $text.Replace('EtgMultiplayerPlugin.ParticipantIdentityPort port, ', '').
                    Replace('EtgMultiplayerPlugin.Peer', 'Peer').Replace('port.', '').
                    Replace('(port)', '()').Replace('(port, ', '(').
                    Replace('internal static ', 'private ')
            }
            Adapt-IdentityPort (One $id '^        internal static byte\[\] BuildSlotAssignment\(.*?^        \}')
            'void SendHello() { uint content = LocalContentFingerprint();'
            Adapt-IdentityPort (One $id 'byte\[\] packet = new byte\[ContentManifest.HelloSize.*?port.SendTo\(packet, port.manualPeer\);')
            '}'
            Adapt-IdentityPort (One $id '^        internal static void HandleParticipantHello\(.*?(?=            if \(port.lobbyRemovedIdentities)')
        } else {
            Method $id BuildSlotAssignment
            'void SendHello() { uint content = LocalContentFingerprint();'
            One (Method $id TickParticipantHello) 'byte\[\] packet = new byte\[ContentManifest.HelloSize.*?SendTo\(packet, manualPeer\);'
            '}'
            One (Method $id HandleParticipantHello) '^        private void HandleParticipantHello\(.*?(?=            if \(lobbyRemovedIdentities)'
        }
        'passed = true; }'
@'
        struct PeerHandle {}
        struct Vector3 { public float x,y,z; public static Vector3 zero; }
        class Peer {
            public Guid participantId;
            public int assignedSlot = 1;
            public bool hostResumeRequired,recoveryRequired,checkpointDeflate,playerShotShell,stablePoof,associatedMeshes;
        }
        class Map { public ulong CatalogStamp=127, LayoutStamp=199; }
        static class Foyer { public static bool DoMainMenu=true; }
        Map pickupWireMap = new Map();
        Guid participantId = Guid.NewGuid(), connectionProcessId = Guid.NewGuid(), admissionAttemptId = Guid.NewGuid();
        Guid assignedAdmissionAttempt, associatedMeshOfferAttempt, wireSessionId;
        HashSet<Guid> retiredAssignmentWires = new HashSet<Guid>();
        byte mySlot;
        uint localOriginBinding;
        byte[] sent;
        bool IsClient, teamEntryCommitted, contentGateReadyLogged, passed, hosting=true;
        int protocolMismatchRejects, contentManifestDeferred, contentManifestRejections, contentManifestMatches;
        PeerHandle manualPeer;
        void EnsureWireSession(){wireSessionId=Guid.NewGuid();}
        void RetireBigShotgunRequests() {}
        void ClearPendingGoopBaselineRefusal() {}
        uint BindPeerOrigin(Peer peer){return 35u;}
        uint LocalContentFingerprint(){return 0x11223344u;}
        void NoteContentDeferral(string s){}
        void LogBoth(string s){}
        void SendTo(byte[] packet,PeerHandle peer){sent=packet;}
        static Guid ReadParticipantId(byte[] bytes,int at){
            byte[] id=new byte[16]; Array.Copy(bytes,at,id,0,16); return new Guid(id);
        }
        public byte[] Hello(){SendHello(); StampSessionOffer(sent); return sent;}
        public byte[] Assign(byte[] hello){
            byte[] p=BuildSlotAssignment(new Peer {participantId=ReadParticipantId(hello,8)});
            StampSessionOffer(p); return p;
        }
        public int Receive(byte[] packet){
            sent=null; passed=false;
            HandleSessionHello(packet,manualPeer);
            if(passed && sent==null) return 0;
            if(!passed && sent!=null && sent[4]==MsgReject) return sent[6];
            return -1;
        }
        public bool Assigned(byte[] packet){
            return TeamEntryWire.Valid(packet,ProtocolRevision) && TryAdmitSlotAssignment(packet);
        }
        public bool Pinned { get { return assignedAdmissionAttempt!=Guid.Empty; } }
    }
}
'@
    ) -join [Environment]::NewLine
}
$code += @'
public static class M6Admission {
    static int checks;
    static void Check(bool pass,string label){checks++; if(!pass) throw new Exception(label);}
    public static int Run(){
        M409.Gate oldHost=new M409.Gate(), oldPeer=new M409.Gate();
        M410.Gate host=new M410.Gate(), peer=new M410.Gate();
        byte[] a=oldPeer.Hello(), b=peer.Hello();
        Check(a.Length==80 && a[6]==255 && BitConverter.ToInt32(a,60)==409,"old hello");
        Check(b.Length==80 && b[6]==255 && BitConverter.ToInt32(b,60)==410,"new hello");
        Check(host.Receive(a)==4,"409 hello entered 410");
        Check(oldHost.Receive(b)==4,"410 hello entered 409");
        Check(host.Receive(b)==0 && oldHost.Receive(a)==0,"same-generation Hello");
        byte[] oldWrong=oldHost.Assign(b), newWrong=host.Assign(a);
        Check(oldWrong.Length==68 && oldWrong[7]==255 && BitConverter.ToInt32(oldWrong,48)==409,"old assignment");
        Check(newWrong.Length==68 && newWrong[7]==255 && BitConverter.ToInt32(newWrong,48)==410,"new assignment");
        Check(!peer.Assigned(oldWrong) && !peer.Pinned,"409 assignment pinned 410");
        Check(!oldPeer.Assigned(newWrong) && !oldPeer.Pinned,"410 assignment pinned 409");
        byte[] slot=host.Assign(b);
        foreach(int offset in new int[]{6,60,61,62,63}) {
            byte[] bad=(byte[])b.Clone(); bad[offset]^=1;
            Check(host.Receive(bad)==4,"Hello wire/revision byte "+offset);
        }
        foreach(int offset in new int[]{7,48,49,50,51}) {
            byte[] bad=(byte[])slot.Clone(); bad[offset]^=1;
            Check(!peer.Assigned(bad) && !peer.Pinned,"SlotAssign wire/revision byte "+offset);
        }
        Check(!peer.Assigned(new byte[67]) && !peer.Pinned,"short assignment");
        Check(host.Receive(new byte[6])==4,"short Hello");
        byte[] content=(byte[])b.Clone(); content[40]^=1;
        Check(host.Receive(content)==2,"content reject is not protocol reject");
        Check(peer.Assigned(slot) && peer.Pinned,"410 pin");
        Check(oldPeer.Assigned(oldHost.Assign(a)) && oldPeer.Pinned,"409 pin");
        M411.Gate currentHost=new M411.Gate(), currentPeer=new M411.Gate();
        M410.Gate priorHost=new M410.Gate(), priorPeer=new M410.Gate();
        byte[] hello411=currentPeer.Hello(), hello410=priorPeer.Hello();
        Check(hello411.Length==80 && hello411[6]==255 && BitConverter.ToInt32(hello411,60)==411,"411 Hello wire");
        Check(currentHost.Receive(hello410)==4 && priorHost.Receive(hello411)==4,"410/411 Hello both rejected");
        Check(currentHost.Receive(hello411)==0,"411 Hello admitted");
        byte[] wrong410=priorHost.Assign(hello411), wrong411=currentHost.Assign(hello410), slot411=currentHost.Assign(hello411);
        Check(slot411.Length==68 && slot411[7]==255 && BitConverter.ToInt32(slot411,48)==411,"411 SlotAssign wire");
        Check(!currentPeer.Assigned(wrong410) && !currentPeer.Pinned,"410 assignment cannot pin 411");
        Check(!priorPeer.Assigned(wrong411) && !priorPeer.Pinned,"411 assignment cannot pin 410");
        foreach(int offset in new int[]{6,60,61,62,63}) {
            byte[] bad=(byte[])hello411.Clone(); bad[offset]^=1; Check(currentHost.Receive(bad)==4,"411 Hello wire/revision byte "+offset);
        }
        foreach(int offset in new int[]{7,48,49,50,51}) {
            byte[] bad=(byte[])slot411.Clone(); bad[offset]^=1; Check(!currentPeer.Assigned(bad) && !currentPeer.Pinned,"411 assignment byte "+offset);
        }
        byte[] badContent=(byte[])hello411.Clone(); badContent[40]^=1;
        Check(currentHost.Receive(badContent)==2 && currentHost.Receive(new byte[6])==4,"411 content/short reasons");
        Check(!currentPeer.Assigned(new byte[67]) && !currentPeer.Pinned,"411 short assignment");
        Check(currentPeer.Assigned(slot411) && currentPeer.Pinned,"411 same-generation pin");
        M412.Gate liveHost=new M412.Gate(), livePeer=new M412.Gate();
        M411.Gate lastPeer=new M411.Gate();
        byte[] hello412=livePeer.Hello();
        Check(hello412.Length==80 && hello412[6]==255 && BitConverter.ToInt32(hello412,60)==412,"412 Hello wire");
        Check(liveHost.Receive(hello411)==4 && currentHost.Receive(hello412)==4,"411/412 Hello both rejected");
        Check(liveHost.Receive(hello412)==0,"412 Hello admitted");
        byte[] slot412=liveHost.Assign(hello412);
        Check(slot412.Length==68 && slot412[7]==255 && BitConverter.ToInt32(slot412,48)==412,"412 SlotAssign wire");
        Check(!livePeer.Assigned(currentHost.Assign(hello412)) && !livePeer.Pinned,"411 assignment cannot pin 412");
        Check(!lastPeer.Assigned(liveHost.Assign(hello411)) && !lastPeer.Pinned,"412 assignment cannot pin 411");
        foreach(int offset in new int[]{6,60,61,62,63}) {
            byte[] bad=(byte[])hello412.Clone(); bad[offset]^=1; Check(liveHost.Receive(bad)==4,"412 Hello wire/revision byte "+offset);
        }
        foreach(int offset in new int[]{7,48,49,50,51}) {
            byte[] bad=(byte[])slot412.Clone(); bad[offset]^=1; Check(!livePeer.Assigned(bad) && !livePeer.Pinned,"412 assignment byte "+offset);
        }
        byte[] badLiveContent=(byte[])hello412.Clone(); badLiveContent[40]^=1;
        Check(liveHost.Receive(badLiveContent)==2 && liveHost.Receive(new byte[6])==4,"412 content/short reasons");
        Check(!livePeer.Assigned(new byte[67]) && !livePeer.Pinned,"412 short assignment");
        Check(livePeer.Assigned(slot412) && livePeer.Pinned,"412 same-generation pin");
        M413.Gate host413=new M413.Gate(), peer413=new M413.Gate();
        byte[] hello413=peer413.Hello(), slot413=host413.Assign(hello413);
        Check(hello413[6]==255 && BitConverter.ToInt32(hello413,60)==413 && host413.Receive(hello413)==0,"413 Hello");
        Check(host413.Receive(hello412)==4 && liveHost.Receive(hello413)==4,"412/413 Hello rejected");
        Check(!peer413.Assigned(liveHost.Assign(hello413)) && !peer413.Pinned,"412 cannot assign 413");
        Check(!new M412.Gate().Assigned(host413.Assign(hello412)),"413 cannot assign 412");
        Check(slot413[7]==255 && BitConverter.ToInt32(slot413,48)==413 && peer413.Assigned(slot413) && peer413.Pinned,"413 pin");
        M414.Gate host414=new M414.Gate(), peer414=new M414.Gate();
        byte[] hello414=peer414.Hello(), slot414=host414.Assign(hello414);
        Check(hello414[6]==255 && BitConverter.ToInt32(hello414,60)==414 && host414.Receive(hello414)==0,"414 Hello");
        Check(host414.Receive(hello413)==4 && host413.Receive(hello414)==4,"413/414 Hello rejected");
        Check(!peer414.Assigned(host413.Assign(hello414)) && !peer414.Pinned,"413 cannot assign 414");
        Check(!new M413.Gate().Assigned(host414.Assign(hello413)),"414 cannot assign 413");
        Check(slot414[7]==255 && BitConverter.ToInt32(slot414,48)==414 && peer414.Assigned(slot414) && peer414.Pinned,"414 pin");
        M415.Gate host415 = new M415.Gate(), peer415 = new M415.Gate();
        byte[] hello415 = peer415.Hello(), slot415 = host415.Assign(hello415);
        Check(hello415[6] == 255 && BitConverter.ToInt32(hello415, 60) == 415 && host415.Receive(hello415) == 0,
            "415 Hello baseline");
        Check(slot415[7] == 255 && BitConverter.ToInt32(slot415, 48) == 415 && peer415.Assigned(slot415) && peer415.Pinned,
            "415 assignment baseline");
        MCurrent.Gate candidateHost=new MCurrent.Gate(), candidatePeer=new MCurrent.Gate();
        int current=MCurrent.WireProtocol.CompatibilityRevision;
        byte[] offer=candidatePeer.Hello(), assignment=candidateHost.Assign(offer);
        Check(offer[6]==255 && BitConverter.ToInt32(offer,60)==current && candidateHost.Receive(offer)==0,"current Hello");
        Check(candidateHost.Receive(hello414)==4 && host414.Receive(offer)==4,"414/current Hello rejected");
        Check(!candidatePeer.Assigned(host414.Assign(offer)) && !candidatePeer.Pinned,"414 cannot assign current");
        Check(!new M414.Gate().Assigned(candidateHost.Assign(hello414)),"current cannot assign 414");
        Check(candidateHost.Receive(hello415) == 4 && host415.Receive(offer) == 4, "415/current Hello rejected both ways");
        Check(!candidatePeer.Assigned(host415.Assign(offer)) && !candidatePeer.Pinned, "415 cannot assign current");
        var legacy = new M415.Gate();
        Check(!legacy.Assigned(candidateHost.Assign(legacy.Hello())) && !legacy.Pinned, "current cannot assign 415");
        Check(offer.Length == 80 && assignment.Length == 68, "current Hello and TeamEntry lengths");
        byte[] previousHello=(byte[])offer.Clone(), previousSlot=(byte[])assignment.Clone();
        BitConverter.GetBytes(current-1).CopyTo(previousHello,60);
        BitConverter.GetBytes(current-1).CopyTo(previousSlot,48);
        Check(candidateHost.Receive(previousHello)==4 && !candidatePeer.Assigned(previousSlot) && !candidatePeer.Pinned,"previous generation rejected");
        Check(assignment[7]==255 && BitConverter.ToInt32(assignment,48)==current && candidatePeer.Assigned(assignment) && candidatePeer.Pinned,"current pin");
        return checks;
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/warn:0'
$checks = [M6Admission]::Run()
"M6_ADMISSION PASS checks=$checks wire=255 historical 409..415 and current, previous generation rejected; same-generation admitted (Hello + SlotAssign); offline C#5, native=false network=false"
