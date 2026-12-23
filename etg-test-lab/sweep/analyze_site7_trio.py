"""Site7 trio trace oracle. No counter/ACK can stand in for a native callback."""
import argparse
import json
import re
import sys
from pathlib import Path

CASES = ('normal', 'grace', 'timeout_rebind', 'source_gen', 'fairness')
ROLES = ('Host', 'A', 'B')
BIRTH = ('wire', 'epoch', 'slot', 'binding', 'shot', 'borrow')
START = BIRTH + ('postSeq',)
MESSAGE = START + ('kind', 'floor', 'eventKind', 'name')


def key(row, fields):
    return tuple(row[k] for k in fields)


def field_rows(path):
    with path.open(encoding='utf-8-sig') as f:
        return [json.loads(line) for line in f if line.strip()]


def detail(text):
    keys = 'frame floor epoch wire dir slot binding shot borrow postSeq stream:seq kind eventKind stage playingId startSeq reason name'.split()
    # Delimited key names, not whitespace token positions: reason may contain spaces.
    pattern = ' '.join(re.escape(k) + '=(.*?)' for k in keys)
    m = re.fullmatch(pattern, text)
    if not m:
        raise ValueError('malformed detail')
    d = dict(zip(keys, m.groups()))
    for k in ('frame','floor','epoch','slot','binding','shot','borrow','postSeq','playingId','startSeq'):
        d[k] = int(d[k])
    return d


ERRORS={'scenario_failed','bepinex_error','runner_error','runner_failed','driver_error','unity_error',
        'runtime_exception','log_error','probe_drop','probe_overflow'}

def check_process_errors(events, label):
    for r in events:
        typ=r['type']; stage=r.get('payload',{}).get('stage')
        p=r.get('payload',{})
        if typ=='probe_hook_warn' and (p.get('hook')=='flush_error' or
                (p.get('hook')=='event_queue' and (type(p.get('dropped')) is not int or p['dropped']!=0))):
            raise ValueError('%s: %s at seq %s' % (label,p.get('hook'),r.get('seq')))
        if typ in ERRORS or stage in ERRORS:
            raise ValueError('%s: %s at seq %s' % (label, stage if stage in ERRORS else typ, r.get('seq')))


def check_bep_log(path,label):
    # OnDestroy can log after the probe listener has been detached.
    with path.open(encoding='utf-8-sig',errors='replace') as f:
        for n,line in enumerate(f,1):
            if re.search(r'\[\s*(?:error|fatal)\s*(?:\]|:)|\bdriver_error\s*:\s*probe\s+flush_error\b',line,re.I):
                raise ValueError('%s: BepLog error at line %d' % (label,n))


def read_run(root):
    manifest = json.loads((root/'trio.json').read_text(encoding='utf-8-sig'))
    case, run = manifest['case'], manifest['run']
    if manifest.get('runnerError'): raise ValueError('runner_error: '+str(manifest['runnerError']))
    if case not in CASES or not re.fullmatch('[0-9a-f]{32}', run):
        raise ValueError('invalid run/case')
    allrows, obs, actors = {}, {}, set()
    extra='B' if case=='timeout_rebind' else 'A' if case=='source_gen' else None
    generations=[(r,r+'-1',1) for r in ROLES]
    if extra and (extra+'_gen2' in manifest.get('ids',{}) or (root/(extra+'_gen2.Events')).exists()):
        label=extra+'_gen2'
        if not all(re.fullmatch('[0-9a-f]{32}',manifest.get('ids',{}).get(g,'')) for g in (label,extra+'-1')) or manifest['ids'][label]==manifest['ids'][extra+'-1']:
            raise ValueError('replacement must have a distinct client identity')
        generations.append((extra,label,2))
    expected_logs={label+'.Events' for _,label,_ in generations}
    if any(f.name not in expected_logs for f in root.glob('*.Events')):
        raise ValueError('unexpected generation event log')
    for role,label,gen in generations:
        outkey=role if gen==1 else label
        expected = 'host' if role == 'Host' else 'client'
        events = field_rows(root/(label+'.Events'))
        check_bep_log(root/(label+'.BepLog'),label)
        check_process_errors(events,label)  # all rows, including startup and after the case seal
        begins, ends = [[r for r in events if r['type'] == t] for t in ('case_begin','case_end')]
        if len(begins)!=1 or len(ends)!=1 or begins[0]['seq']>=ends[0]['seq']:
            raise ValueError(role+': missing complete case window')
        for r in (begins[0], ends[0]):
            p=r['payload']
            if (r['role'], p['instance'], p['generation'], p['run'], p['caseId'])!=(expected,role,gen,run,case):
                raise ValueError(role+': wrong window identity')
            actors.add(p['actorSlot'])
        obs[outkey]=[r for r in events if begins[0]['seq'] < r['seq'] < ends[0]['seq']]
        for j in obs[outkey]:
            if j['type'] in ('trio_gen1_join','trio_gen2_join'):
                q=j['payload']
                if (q.get('run'),q.get('instance'),q.get('caseId'),q.get('generation'),j.get('role'))!=(run,role,case,gen,expected):
                    raise ValueError(label+': foreign admission marker')
        rows=[]; sealed=False; summarized=False
        for r in field_rows(root/(label+'.site7_summary.ndjson')):
            p=r['payload']
            if r['role']!=expected or summarized:
                raise ValueError(role+': wrong role/trailing batch')
            if r['type']=='site7_audio_summary' and sealed and (p['case'],p['slot'])==(case, begins[0]['payload']['actorSlot']):
                summarized=True; continue
            if r['type']!='site7_audio_detail' or sealed or (p['caseId'],p['actorSlot'])!=(case,begins[0]['payload']['actorSlot']):
                raise ValueError(role+': invalid batch')
            if p['detail']=='overflow=0':
                sealed=True
            elif p['detail'].startswith('overflow='):
                raise ValueError(role+': overflow')
            else: rows.append(detail(p['detail']))
        if not summarized: raise ValueError(role+': no complete batch')
        allrows[outkey]=rows
    if len(actors)!=1 or next(iter(actors)) not in (1,2): raise ValueError('source slot disagreement')
    return case, allrows, obs, next(iter(actors))


def grade(case, rows, obs, slot, _checked_hops=False):
    a,h,b=rows["A"]+rows.get("A_gen2",[]),rows["Host"],rows["B"]
    def observations(role,typ): return [r for r in obs.get(role,[]) if r["type"]==typ]
    def payload(role,typ): return [r["payload"] for r in observations(role,typ)]
    if case=="grace" and not any(r["stage"]=="PostEvent" and r["kind"]=="StartPlay" and r["playingId"] and r["slot"]==slot for r in b):
        return "FAIL","missing actual B post before loading"

    fail=lambda msg: ('FAIL',msg)
    plays=[r for r in b if r['stage']=='PostEvent' and r['kind']=='StartPlay' and r['slot']==slot]
    if not plays: return fail('B missing actual StartPlay PostEvent')
    def same(x,r):
        return key(x,MESSAGE)==key(r,MESSAGE)
    def uplink(r,senders):
        # Retries repeat the same packet; business identity alone is insufficient.
        sent={x['stream:seq'] for x in senders if x['stage']=='Sent' and x['dir']=='C2H' and same(x,r)}
        got={x['stream:seq'] for x in h if x['stage']=='Accepted' and x['dir']=='C2H' and same(x,r)}
        return len(sent)==1 and sent==got and re.fullmatch(r'[1-9][0-9]*:[1-9][0-9]*',next(iter(sent)))
    # Bind a Host send to the destination using only Host-local evidence. The
    # retirement frame and the gap before a new binding are not either lifetime.
    absent=observations('Host','trio_peer_absent') if case=='timeout_rebind' else []
    first_new_frame=None
    if absent:
        retirement=absent[0]
        peers=[q['frame'] for q in observations('Host','trio_peer')
               if q['seq']>retirement['seq'] and q['payload']['target']==retirement['payload']['target']
               and q['payload']['binding'] not in (0,retirement['payload']['oldBinding'])]
        first_new_frame=min(peers,default=None)
    def destination(x):
        if not absent or x['frame']<retirement['frame']:return 'B'
        if x['frame']>retirement['frame'] and first_new_frame is not None and x['frame']>=first_new_frame:
            return 'B_gen2'
        return None
    def relayed(r,index,dispatch=True):
        if r['dir']!='relay' or not re.fullmatch(r'[1-9][0-9]*:[1-9][0-9]*',r['stream:seq']):return False
        def on_link(x,stage):
            return x['stage']==stage and x['dir']=='relay' and same(x,r) and x['stream:seq']==r['stream:seq']
        if not any(on_link(x,'Sent') and destination(x)=='B' for x in h):return False
        accepted=False
        for x in b[:index]:
            if on_link(x,'Accepted'):accepted=True
            if dispatch and accepted and on_link(x,'Dispatch'):return True
        return accepted and not dispatch

    if not _checked_hops:
        # A packet number is local to one connection, not shared across hops
        # or a reconnect. Compare transport data only, not native callback IDs.
        seen={}; numbered={}
        old_births={key(r,BIRTH) for r in plays}
        for role,rr in rows.items():
            for x in rr:
                direction=x['dir']; stage=x['stage']
                if (direction,role=='Host',stage) not in (
                        ('C2H',False,'Sent'),('C2H',True,'Accepted'),
                        ('relay',True,'Sent'),('relay',False,'Accepted')):continue
                num=x['stream:seq']
                if direction=='C2H':
                    if role not in ('Host','A','A_gen2'):continue
                    lifetime=role if role!='Host' else 'A'
                    if role=='Host' and case=='source_gen' and any(
                            q['payload'].get('binding')==x['binding'] for q in observations('A_gen2','trio_gen2_join')):
                        lifetime='A_gen2'
                else:
                    if role not in ('Host','B','B_gen2'):continue
                    lifetime=role if role!='Host' else destination(x)
                if not re.fullmatch(r'[1-9][0-9]*:[1-9][0-9]*',num):return fail('invalid hop packet number')
                k=(direction,lifetime,num)
                logical=key(x,MESSAGE)
                if seen.setdefault(k,logical)!=logical:return fail('conflicting logical payloads for one hop packet number')
                # Repeated observations on either endpoint are legal only for
                # the original number. Different hops and reconnects stay independent.
                link=numbered.setdefault((direction,lifetime,logical),{})
                if link.setdefault(stage,num)!=num:return fail('one hop payload has multiple packet numbers')
        for (direction,lifetime,logical),link in numbered.items():
            if len(set(link.values()))==1:continue
            if (case=='timeout_rebind' and direction=='C2H' and logical[:len(BIRTH)] in old_births
                    and logical[len(START)]=='End'):
                return 'NOT_COVERED','no matching A-to-Host old End challenge'
            return fail('sender/receiver disagree on hop packet number')

    active={}; finished={}
    for index,r in enumerate(b):
        if r['slot']!=slot: continue
        ident=key(r,BIRTH)
        if r['stage']=='PostEvent' and r['kind']=='StartPlay':
            seq=r['postSeq']; pid=r['playingId']
            if not pid or not seq or r['startSeq']!=seq or not all(r[k] for k in ('wire','binding','shot','borrow')):
                return fail('unbound/failed B PostEvent')
            if (ident,seq) in active or (ident,seq) in finished: return fail('duplicate start')
            if pid in active.values():return fail('playing ID reused by overlapping voices')
            if not (uplink(r,a) and relayed(r,index)):
                return fail('unproven A/Host/B path')
            if any(x['stage']=='PostEvent' and x['dir']=='relay' and key(x,START)==key(r,START) for x in a):
                return fail('source echo')
            active[ident,seq]=pid
        if r['stage']=='StopPlayingID':
            k=ident,r['startSeq']
            if r['kind'] not in ('End','StopLoop') or k not in active or active[k]!=r['playingId']:
                return fail('wrong, repeated or cross-generation StopPlayingID')
            if not uplink(r,a):
                if case=='timeout_rebind' and r['kind']=='End':
                    return 'NOT_COVERED','no matching A-to-Host old End challenge'
                return fail('unproven terminal uplink')
            if not relayed(r,index):return fail('unproven terminal relay')
            finished[k]=r; del active[k]
    # An occupied connection is explicitly retired in the rebind case; its old End
    # is no longer owed to the old connection. Never allow it in a new lifetime.
    if active and case not in ('timeout_rebind','source_gen'): return fail('B start not retired exactly once')
    if case=='normal': return 'PASS','A to Host to B, native start and exact stop'
    if case=='timeout_rebind':
        retired=payload('Host','trio_peer_absent')
        if not retired:return 'BLOCKED','formal old B retirement not observed'
        old=retired[0]; target=old['target']; oldbind=old['oldBinding']
        if type(oldbind) is not int or not 0<oldbind<=0xffffffff:return fail('invalid retired binding')
        if any((p.get('actualSlot'),p.get('binding'))!=(target,oldbind)
               for p in payload('B','trio_gen1_join')):return fail('retirement does not match original B admission')
        before=[r for r in observations('Host','trio_peer') if r['seq']<observations('Host','trio_peer_absent')[0]['seq']
                and r['payload']['binding']==oldbind and r['payload']['target']==target and r['payload']['limit']==8 and r['payload']['age']>=7]
        if old.get('oldLimit')!=8 or old.get('oldAge',0)<old['oldLimit'] or not before:return 'NOT_COVERED','ordinary threshold approach not observed before retire'
        if 'B_gen2' not in rows:return 'BLOCKED','second incarnation not observed'
        joined=observations('B_gen2','trio_gen2_join')
        new=rows['B_gen2']; oldkeys={key(p,BIRTH) for p in plays}
        if any(key(e,BIRTH) in oldkeys and e['kind'] in ('End','StopLoop') for e in new):return fail('old terminal delivered to replacement')
        if not joined:
            if old.get('held') is True and payload('B_gen2','trio_gen2_result'):return 'BLOCKED','SEAT_REUSE_UNSUPPORTED: old slot reserved, fresh client did not obtain it'
            return 'NOT_COVERED','no verified same-seat replacement'
        after=[r for r in observations('Host','trio_peer') if r['seq']>observations('Host','trio_peer_absent')[0]['seq'] and r['payload']['target']==target and r['payload']['binding'] not in (0,oldbind)]
        if len(joined)!=1 or type(target) is not int or target not in (1,2) or target==slot:return fail('invalid replacement seat/admission')
        j=joined[0]; p=j['payload']; bind=p.get('binding')
        if (type(p.get('actualSlot')) is not int or p['actualSlot']!=target or type(bind) is not int or
            not 0<bind<=0xffffffff or bind==oldbind or not after or
            any(type(q['payload']['binding']) is not int or q['payload']['binding']!=bind for q in after)):return fail('Host/replacement binding or slot mismatch')
        posts=[r for r in new if r['stage']=='PostEvent' and r['kind']=='StartPlay' and r['slot']==slot]
        if not posts or any(key(r,BIRTH) in oldkeys or not r['playingId'] or r['frame']<=j['frame'] for r in posts):
            return fail('replacement lacks distinct native post strictly after local admission')
        # Without a genuine old End at Host, non-delivery to B' proves nothing.
        retire_frame=observations('Host','trio_peer_absent')[0]['frame']
        def closed_before_retire(play):
            stop=finished.get((key(play,BIRTH),play['postSeq']))
            if stop is None:return False
            # finished already proves the exact old B ID/start and both hops.
            if stop['kind']=='StopLoop':return True
            # For End, require Host acceptance followed by the matching relay
            # before retirement. Never compare B's clock with Host's.
            accepted=None
            for x in h:
                if x['frame']>=retire_frame or not same(x,stop):continue
                if x['stage']=='Accepted' and x['dir']=='C2H':
                    accepted=min(accepted,x['frame']) if accepted is not None else x['frame']
                elif (x['stage']=='Sent' and x['dir']=='relay' and x['stream:seq']==stop['stream:seq']
                      and accepted is not None and accepted<=x['frame']):return True
            return False
        def challenged(play):
            # A recorded closure with ambiguous timing is not an active challenge.
            if (key(play,BIRTH),play['postSeq']) in finished:return False
            # Compare only Host frames: the matched start must already have
            # been relayed toward the old connection, not first sent to B'.
            if not any(x['stage']=='Sent' and x['dir']=='relay' and same(x,play)
                       and x['stream:seq']==play['stream:seq'] and x['frame']<retire_frame for x in h):return False
            def followed(rr,stage,end):
                started=False
                for x in rr:
                    if x['dir']!='C2H' or x['stage']!=stage:continue
                    if same(x,play):started=True
                    if same(x,end) and started:return True
                return False
            return any(e['stage']=='Sent' and e['dir']=='C2H' and e['kind']=='End'
                       and key(e,BIRTH)==key(play,BIRTH) and e['floor']==play['floor']
                       and uplink(e,rows['A']) and followed(rows['A'],'Sent',e) and followed(h,'Accepted',e)
                       # Host-local native frames; a pre-retirement normal End
                       # or repeated observations of that packet are not a challenge.
                       and min(x['frame'] for x in h if x['stage']=='Accepted' and x['dir']=='C2H' and same(x,e))>retire_frame
                       for e in rows['A'])
        candidates=[p for p in plays if not closed_before_retire(p)]
        if not candidates or not all(challenged(p) for p in candidates):
            return 'NOT_COVERED','no matching A-to-Host old End challenge'
        # Keep the common native/transport oracle, but never let B' borrow a
        # Sent from B or an unassigned interval. Uplink evidence is independent.
        follow=dict(rows,B=new,Host=[x for x in h if x['dir']!='relay' or destination(x)=='B_gen2'])
        return grade('normal',follow,obs,slot,_checked_hops=True)

    if case=='source_gen':
        # A sender's sidecar and admission belong to one process generation.
        # A same-process reborrow is not a process restart, even if B sees two IDs.
        def admitted_send(r, name, gen, end):
            joins=observations(name,'trio_gen%d_join' % gen)
            if len(joins)!=1: return False
            j=joins[0]; p=j['payload']
            if (p.get('instance'),p.get('generation'),p.get('caseId'),p.get('actualSlot'),p.get('actorSlot'))!=('A',gen,case,slot,slot):
                return False
            if type(p.get('binding')) is not int or p['binding']!=r['binding'] or p['binding']==0: return False
            if any(x['stage']=='Sent' and x['dir']=='C2H' and x['kind']=='StartPlay' and key(x,START)==key(r,START)
                   for x in rows.get('A' if gen==2 else 'A_gen2',[])):return False
            own=rows.get(name,[]); other=rows.get('A' if gen==2 else 'A_gen2',[])
            starts=[i for i,x in enumerate(own) if x['stage']=='Sent' and x['dir']=='C2H' and x['kind']=='StartPlay'
                    and key(x,START)==key(r,START) and x['frame']>=j['frame']]
            # A Sent callback is emitted again on retransmit. Only the same
            # process and the same nonzero transport stream:sequence identify a copy.
            packets={(gen,own[i]['stream:seq']) for i in starts}
            if len(packets)!=1 or not re.fullmatch(r'[1-9][0-9]*:[1-9][0-9]*',own[starts[0]]['stream:seq']):return False
            # A replacement cannot supply the original process's terminal.
            return (uplink(end,own[starts[0]+1:]) and not any(
                x['stage']=='Sent' and x['dir']=='C2H' and same(x,end) for x in other))
        if 'A_gen2' not in rows or not observations('A_gen2','trio_gen2_join'):
            return 'NOT_COVERED','INTERLEAVING_NOT_COVERED: no admitted replacement source'
        # Within the B process only; compare ledger order, not cross-process frames.
        for j,second in enumerate(b):
            if second['stage']!='PostEvent' or second['kind']!='StartPlay' or second['slot']!=slot:continue
            newkey=key(second,BIRTH),second['postSeq']
            stops=[n for n in range(j+1,len(b)) if b[n]['stage']=='StopPlayingID' and
                   (key(b[n],BIRTH),b[n]['startSeq'])==newkey and b[n]['playingId']==second['playingId']]
            if len(stops)!=1 or not admitted_send(second,'A_gen2',2,b[stops[0]]):continue
            old=[]
            for i,first in enumerate(b[:j]):
                if first['stage']!='PostEvent' or first['kind']!='StartPlay' or first['slot']!=slot:continue
                if first['binding']==second['binding']:continue
                if (first['wire'],first['floor'],first['epoch'])!=(second['wire'],second['floor'],second['epoch']):continue
                oldkey=key(first,BIRTH),first['postSeq']
                if any(x['stage']=='StopPlayingID' and (key(x,BIRTH),x['startSeq'])==oldkey for x in b[i+1:j]):continue
                old.append((first,oldkey))
            if not old or len({v['playingId'] for v,_ in old} | {second['playingId']})!=len(old)+1:continue
            if not set(active).issubset({k for _,k in old}):continue
            proven=set(); witnesses=set()
            for first,oldkey in old:
                for n in range(j+1,stops[0]):
                    end=b[n]
                    if end['kind']!='End' or key(end,BIRTH)!=oldkey[0] or end['floor']!=first['floor']:continue
                    if end['stage'] not in ('Playback','StopPlayingID') or not admitted_send(first,'A',1,end):continue
                    packet=(end['kind'],key(end,START))
                    borrow_wide=(end['stage']=='Playback' and end['startSeq']==0 and end['playingId']==0)
                    if packet in witnesses and not borrow_wide:continue
                    if end['stage']=='Playback':
                        if oldkey not in active or not relayed(end,n,False):continue
                        if any(x['stage'] in ('Dispatch','StopPlayingID') and same(x,end)
                               and x['dir']=='relay' for x in b):continue
                        # A rejected lifecycle End has no native ID/startSeq and
                        # applies to the whole borrow. A named witness is per voice.
                        if end['startSeq'] not in (0,first['postSeq']) or end['playingId'] not in (0,first['playingId']):continue
                    elif not (oldkey in finished and end['startSeq']==first['postSeq'] and end['playingId']==first['playingId'] and
                              any(x['stage']=='Dispatch' and same(x,end) and x['stream:seq']==end['stream:seq']
                                  and x['dir']=='relay' for x in b[j+1:n])):continue
                    proven.add(oldkey); witnesses.add(packet); break
            if len(proven)==len(old):return 'PASS','all live old voices covered by matching late End evidence; new ID stopped once'
        if any((key(p,BIRTH),p['postSeq']) in active and p['binding']==q['payload'].get('binding')
               for p in plays for q in observations('A_gen2','trio_gen2_join')):
            return fail('new generation native ID not stopped exactly once')
        return 'NOT_COVERED','INTERLEAVING_NOT_COVERED'
    if case=='grace':
        if payload('A','trio_grace_blocked'):return 'BLOCKED','NO_LEGAL_SAME_FLOOR_LOAD_WITH_LIVE_VOICE'
        series=observations('Host','trio_peer')
        # Compare frames only within a process; mixed-role order follows the correlated event chain.
        for play in plays:
            if not any(e['stage']=='StopPlayingID' and e['kind']=='End' and key(e,BIRTH)==key(play,BIRTH)
                       and e['startSeq']==play['postSeq'] and e['playingId']==play['playingId'] for e in b):continue
            for e in h:
                if e['kind']!='End' or e['stage']!='Accepted' or key(e,BIRTH)!=key(play,BIRTH):continue
                for lo,hi in zip(series,series[1:]):
                    x,y=lo['payload'],hi['payload']
                    if not (lo['frame']<=e['frame']<=hi['frame'] and x['binding']==y['binding']!=0 and x['target']==y['target']
                            and all(z['limit']>=30 and 8<=z['age']<30 for z in (x,y))):continue
                    rec=next((r for r in series if r['frame']>hi['frame'] and r['payload']['target']==x['target']
                              and r['payload']['binding']==x['binding'] and r['payload']['age']<8),None)
                    if rec is None:continue
                    if any(lo['seq']<=q['seq'] and q['payload']['target']==x['target'] and q['payload']['binding']!=x['binding'] for q in series):continue
                    # Host and B use the same Windows QPC; confirm the recovered peer locally on B
                    # before using the *native detail frame*, not the later polling timestamp.
                    mark=next((q for q in observations('B','trio_recovery_seen') if q['payload']['binding']==x['binding']
                               and type(q['payload'].get('localOriginBinding')) is int
                               and q['payload']['localOriginBinding']==x['binding']
                               and type(q['payload'].get('localSlot')) is int and q['payload']['localSlot']==x['target']
                               and q['payload']['target']==x['target'] and q['payload']['age']<8
                               and q['tMonoMs']>=rec['tMonoMs']),None)
                    if mark is None:continue
                    if any(r['frame']>=lo['frame'] for r in observations('Host','trio_peer_absent')):continue
                    # Require proof the same start was live prior to grace and B actually stopped
                    # it after the original binding recovered. Live mirrors carry local timestamps.
                    live=[]
                    for w in observations('B','trio_live_detail'):
                        x=detail(w['payload']['detail'])
                        if key(x,BIRTH)==key(play,BIRTH) and x['playingId']==play['playingId']:live.append((w['tMonoMs'],x))
                    if not any(t<lo['tMonoMs'] and x['stage']=='PostEvent' and x['postSeq']==play['postSeq'] for t,x in live):continue
                    if not any(t>mark['tMonoMs'] and x['frame']>mark['frame'] and x['stage']=='StopPlayingID' and x['kind']=='End' and x['startSeq']==play['postSeq'] for t,x in live):continue
                    return 'PASS','original End accepted during measured grace and stopped by B after recovery'
        return 'NOT_COVERED','no same-tenure grace End evidence'
    # Shared sender has a fixed 64-entry window. Find a consecutive overlap
    # where the sender actually freed credit, not merely a configured link delay.
    samples=observations('Host','trio_service')
    ordinary=observations('B','audio_post_attempt')
    for left,right in zip(samples,samples[1:]):
        l,r=left['payload'],right['payload']
        if not(l['binding']==r['binding']!=0 and l['target']==r['target'] and l['stream']==r['stream'] and
               min(l['projectile'],l['ordinary'],r['projectile'],r['ordinary'])>0 and
               r['next']>=l['next'] and l['queued']+(r['next']-l['next'])>r['queued']):continue
        # Same machine monotonic timestamps for real callbacks, not sidecar flush time.
        lo,hi=left['tMonoMs'],right['tMonoMs']
        valid=[z for z in ordinary if lo<=z['tMonoMs']<=hi and z['payload'].get('op')=='post' and z['payload'].get('executedOriginal') is True and
                z['payload'].get('playingId',0)>0 and 'OwnedAudioEmitter' in (z['payload'].get('emitterComponents') or []) and
                z['payload'].get('eventName','').startswith('Play_WPN_') and z['payload'].get('caseId')=='fairness' and z['payload'].get('actorSlot')==slot]
        gun=any(any(stop['seq']>start['seq'] and stop['payload'].get('caseId')=='fairness' and stop['payload'].get('executedOriginal') is True and stop['payload'].get('op')=='stop_id' and stop['payload'].get('playingId')==start['payload']['playingId'] for stop in ordinary) for start in valid)
        relay=any(left['frame']<=e['frame']<=right['frame'] and e['dir']=='relay' and e['stage']=='Sent' and
                  e['kind']=='StartPlay' and any(key(e,START)==key(q,START) and e['stream:seq']==q['stream:seq'] for q in plays) for e in h)
        if gun and relay and any(z['seq']>right['seq'] and z['payload']['binding']==l['binding'] and z['payload']['ordinary']==0 and z['payload']['projectile']==0 and z['payload']['queued']==0 for z in samples):
            return 'PASS','overlap, returned ACK credit, two independent progress witnesses and drain'
    return 'NOT_COVERED','no demonstrated serviceable competition, native progress and drain'



def main():
    parser=argparse.ArgumentParser();parser.add_argument('run_dir',type=Path);args=parser.parse_args()
    try: result=grade(*read_run(args.run_dir))
    except (ValueError,KeyError,OSError,TypeError) as e: result=('FAIL',str(e))
    print(json.dumps(dict(zip(('status','reason'),result)),ensure_ascii=False))
    return {'PASS':0,'FAIL':2,'BLOCKED':3,'NOT_COVERED':4}[result[0]]
if __name__=='__main__': sys.exit(main())
