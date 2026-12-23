import copy
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

spec=importlib.util.spec_from_file_location('trio',Path(__file__).resolve().parents[2]/'sweep/analyze_site7_trio.py')
m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
def row(stage,direction,**changes):
    r=dict(frame=9,floor=1,epoch=3,wire='f1',slot=1,binding=42,shot=3,borrow=1,postSeq=5,
           kind='StartPlay',eventKind=1,stage=stage,playingId=0,startSeq=0,reason='',name='Play_loop',dir=direction)
    r.update(changes);r.setdefault('stream:seq','3:'+str(r['postSeq']-3));return r
def data():
    term=lambda stage,direction:row(stage,direction,kind='End',postSeq=6)
    return {'A':[row('Sent','C2H'),term('Sent','C2H')],'Host':[row('Accepted','C2H'),row('Sent','relay'),term('Accepted','C2H'),term('Sent','relay')],
            'B':[row('Accepted','relay'),row('Dispatch','relay'),row('PostEvent','relay',playingId=99,startSeq=5),
                 term('Accepted','relay'),term('Dispatch','relay'),row('StopPlayingID','relay',kind='End',playingId=99,startSeq=5,postSeq=6)]}
class TestTrio(unittest.TestCase):
    def check(self,rows,want,case='normal'):self.assertEqual(m.grade(case,rows,{},1)[0],want)
    def test_native(self): self.check(data(),'PASS')
    def test_independent_uplink_downlink_sequences(self):
        d=data()
        for rows in d.values():
            for r in rows:
                r['stream:seq']=('7:' if r['dir']=='C2H' else '11:')+str(r['postSeq'])
        self.check(d,'PASS')
        for k in ('StartPlay','End'):
            with self.subTest(uplink=k):
                bad=copy.deepcopy(d)
                next(r for r in bad['Host'] if r['stage']=='Accepted' and r['kind']==k)['stream:seq']='7:999'
                self.check(bad,'FAIL')
    def test_same_packet_number_two_payloads(self):
        for hop in ('C2H','relay'):
            d=data()
            for rr in d.values():
                for r in rr:
                    if r['dir']==hop:r['stream:seq']='3:2'
            with self.subTest(hop=hop):self.check(d,'FAIL')
        d=data()
        d['Host'].append(dict(d['Host'][1],frame=12))
        d['A'].append(dict(d['A'][1],frame=12))
        self.check(d,'PASS')
        d['Host'][-1]['name']='Play_other'
        self.check(d,'FAIL')
    def test_one_payload_two_numbers_on_one_hop(self):
        for hop,ends in [('C2H',('A','Host')),('relay',('Host','B'))]:
            for kind in ('StartPlay','End'):
                with self.subTest(hop=hop,kind=kind):
                    d=data()
                    for role in ends:
                        r=next(x for x in d[role] if x['dir']==hop and x['kind']==kind)
                        d[role].append(dict(r,**{'stream:seq':'9:19'}))
                    self.check(d,'FAIL')
        d=data()
        for role in ('Host','B'):
            r=next(x for x in d[role] if x['dir']=='relay' and x['kind']=='StartPlay')
            d[role].append(dict(r,frame=12))
        self.check(d,'PASS')

    def test_forwarded_cue_changed_between_hops(self):
        for kind in ('StartPlay','End'):
            with self.subTest(kind=kind):
                d=data()
                for r in d['Host']+d['B']:
                    if r['dir']=='relay' and r['kind']==kind:r['name']='Play_different_cue'
                self.check(d,'FAIL')

    def test_host_only(self):
        d=data();d['Host']+=d['B'];d['B']=[];self.check(d,'FAIL')
    def test_ack_only(self):d=data();d['B']=[row('Acked','relay')];self.check(d,'FAIL')
    def test_missing_post(self):d=data();del d['B'][2];self.check(d,'FAIL')
    def test_wrong_stop(self):d=data();d['B'][-1]['playingId']=98;self.check(d,'FAIL')
    def test_twice(self):d=data();d['B'].append(d['B'][-1]);self.check(d,'FAIL')
    def test_generation(self):d=data();d['B'][-1]['borrow']=2;self.check(d,'FAIL','source_gen')
    def test_echo(self):d=data();d['A'].append(d['B'][2]);self.check(d,'FAIL')
    def test_no_interleave(self):self.check(data(),'NOT_COVERED','source_gen')
    def test_no_rebind(self):self.check(data(),'BLOCKED','timeout_rebind')
    def test_overflow(self):
        with tempfile.TemporaryDirectory() as t:
            p=Path(t);u='a'*32
            (p/'trio.json').write_text(json.dumps(dict(case='normal',run=u)))
            (p/'Host-1.BepLog').write_text('[Info : probe] ready')
            q=dict(instance='Host',generation=1,run=u,caseId='normal',actorSlot=1)
            (p/'Host-1.Events').write_text('\n'.join(json.dumps(dict(role='host',seq=i,type=k,payload=q)) for i,k in enumerate(['case_begin','case_end'])))
            (p/'Host-1.site7_summary.ndjson').write_text(json.dumps(dict(role='host',type='site7_audio_detail',payload=dict(q,detail='overflow=1'))))
            with self.assertRaisesRegex(ValueError,'overflow'):m.read_run(p)
def event(t,payload,seq=1,frame=9,tm=10):
    return dict(type=t,payload=payload,seq=seq,frame=frame,tMonoMs=tm)
def textrow(r):
    return ' '.join(k+'='+str(r[k]) for k in 'frame floor epoch wire dir slot binding shot borrow postSeq stream:seq kind eventKind stage playingId startSeq reason name'.split())
class TestScenarios(unittest.TestCase):
    def test_grace(self):
        d=data();peer=lambda age:dict(binding=23,target=2,limit=30,age=age)
        d['B'][-1]['frame']=13
        o={'Host':[event('trio_peer',peer(8.1),1,8,10),event('trio_peer',peer(9.1),2,10,20),event('trio_peer',peer(.1),3,12,25)],
           'B':[event('trio_live_detail',dict(detail=textrow(d['B'][2])),1,7,5),event('trio_recovery_seen',dict(peer(.1),localOriginBinding=23,localSlot=2),2,12,25.5),event('trio_live_detail',dict(detail=textrow(d['B'][-1])),3,14,27)]}
        self.assertEqual(m.grade('grace',d,o,1)[0],'PASS')
        bad=copy.deepcopy(o);bad['B'][-1]['tMonoMs']=23
        self.assertNotEqual(m.grade('grace',d,bad,1)[0],'PASS') # after outage but before recovery
        bad=copy.deepcopy(o);bad['B'][1]['payload']['binding']=24
        self.assertNotEqual(m.grade('grace',d,bad,1)[0],'PASS') # anchor on a new binding
        bad=copy.deepcopy(o);bad['B'][-1]['payload']['detail']=textrow(dict(d['B'][-1],frame=11))
        self.assertNotEqual(m.grade('grace',d,bad,1)[0],'PASS') # callback before recovery, polled later
        for field,value in [('localOriginBinding',24),('localOriginBinding',0),('localSlot',1)]:
            bad=copy.deepcopy(o);bad['B'][1]['payload'][field]=value
            self.assertNotEqual(m.grade('grace',d,bad,1)[0],'PASS') # host marker alone is not B's current identity
        bad=copy.deepcopy(o);bad['B'].pop(1)
        self.assertNotEqual(m.grade('grace',d,bad,1)[0],'PASS') # no B-side clock anchor
        o['Host'][1]['payload']['binding']=16
        self.assertEqual(m.grade('grace',d,o,1)[0],'NOT_COVERED')
        o['A']=[event('trio_grace_blocked',{})]
        self.assertEqual(m.grade('grace',d,o,1)[0],'BLOCKED')
    def test_rebind(self):
        d=data();fresh=data()
        for ls in fresh.values():
            for r in ls:
                r['shot']=19;r['stream:seq']='3:'+str(r['postSeq']+3);r['frame']=14
        for r in d['Host']:
            r['frame']=11 if r['kind']=='End' else 7
        d['B_gen2']=fresh['B'];d['Host']+=fresh['Host'];d['A']+=fresh['A']
        old=dict(target=2,oldBinding=8,held=True,oldAge=8.1,oldLimit=8)
        o={'Host':[event('trio_peer',dict(target=2,binding=8,limit=8,age=7.9),1),event('trio_peer_absent',old,2),event('trio_peer',dict(target=2,binding=10,age=0,limit=8),3,12)],
           'B_gen2':[event('trio_gen2_join',dict(actualSlot=2,binding=10),1,8)]}
        # An old receiver's callback cannot be supplied by an after-retirement
        # Host send, even though its packet number and business fields match.
        old_delivered=d
        self.assertEqual(m.grade('timeout_rebind',old_delivered,o,1)[0],'FAIL')
        # Old B need not receive the End, but A must send it and Host must
        # accept exactly that uplink before we may report non-delivery to B'.
        challenge=copy.deepcopy(d)
        challenge['B']=[r for r in challenge['B'] if r['kind']!='End']
        challenge['Host']=[r for r in challenge['Host'] if not (r['shot']==3 and r['kind']=='End' and r['dir']=='relay')]
        self.assertEqual(m.grade('timeout_rebind',challenge,o,1)[0],'PASS')
        d=copy.deepcopy(challenge)
        for kind in ('StartPlay','End'):
            for host_frame in (8,9,10,11):
                with self.subTest(new_downlink=kind,host_frame=host_frame):
                    bad=copy.deepcopy(challenge)
                    sent=next(r for r in bad['Host'] if r['shot']==19 and r['kind']==kind and r['dir']=='relay')
                    sent['frame']=host_frame
                    self.assertEqual(m.grade('timeout_rebind',bad,o,1)[0],'FAIL')
                    sent['frame']=12  # actual replacement binding observed on Host
                    self.assertEqual(m.grade('timeout_rebind',bad,o,1)[0],'PASS')
        # Still deliver the first old lifecycle End to Host after retirement.
        # It cannot challenge B' if an earlier, independently delivered StopLoop
        # already silenced that exact old native ID.
        stopped=copy.deepcopy(challenge)
        def stop(stage,direction,**more):
            return row(stage,direction,kind='StopLoop',eventKind=2,name='Stop_loop',
                       postSeq=7,frame=8,**more)
        stopped['A'].insert(1,stop('Sent','C2H'))
        stopped['Host'][2:2]=[stop('Accepted','C2H'),stop('Sent','relay')]
        stopped['B'] += [stop('Accepted','relay'),stop('Dispatch','relay'),
                         stop('StopPlayingID','relay',startSeq=5,playingId=99)]
        self.assertEqual(m.grade('timeout_rebind',stopped,o,1)[0],'NOT_COVERED')
        # Keep the normally stopped voice and add a distinct old voice that was
        # still active when B retired. Its own late End is the actual challenge.
        mixed=copy.deepcopy(stopped)
        for role in ('A','Host','B'):
            for r in challenge[role]:
                if r['shot']==3:
                    mixed[role].append(dict(r,shot=23,playingId=100 if r['playingId'] else 0,
                                            **{'stream:seq':'13:'+r['stream:seq'].split(':')[1]}))
        self.assertEqual(m.grade('timeout_rebind',mixed,o,1)[0],'PASS')
        for role in ('A','Host'):
            bad=copy.deepcopy(mixed)
            bad[role]=[r for r in bad[role] if not (r['shot']==23 and r['kind']=='End')]
            self.assertEqual(m.grade('timeout_rebind',bad,o,1)[0],'NOT_COVERED')
        # Full old-generation End: distinct voice, exact native ID and both hops.
        closed=data()
        for rr in closed.values():
            for r in rr:
                r.update(shot=31,frame=6 if r['kind']=='End' else 5,
                         playingId=101 if r['playingId'] else 0)
                r['stream:seq']='23:'+r['stream:seq'].split(':')[1]
        for keep_active,want in ((True,'PASS'),(False,'NOT_COVERED')):
            with self.subTest(closed_by_end=True,active_at_retire=keep_active):
                sample=copy.deepcopy(challenge)
                for role,rr in closed.items():
                    sample[role]=rr+[r for r in sample[role] if keep_active or r['shot']!=3]
                self.assertEqual(m.grade('timeout_rebind',sample,o,1)[0],want)
        # The new receiver lifetime may reuse an old relay packet number.
        reuse=copy.deepcopy(challenge)
        for r in reuse['Host']+reuse['B_gen2']:
            if r['shot']==19 and r['dir']=='relay':r['stream:seq']='3:'+str(r['postSeq']-3)
        self.assertEqual(m.grade('timeout_rebind',reuse,o,1)[0],'PASS')
        bad=copy.deepcopy(challenge)
        next(r for r in bad['Host'] if r['shot']==3 and r['stage']=='Sent' and r['kind']=='StartPlay')['frame']=10
        self.assertNotEqual(m.grade('timeout_rebind',bad,o,1)[0],'PASS')
        bad=copy.deepcopy(o);bad['B']=[event('trio_gen1_join',dict(actualSlot=2,binding=77))]
        self.assertEqual(m.grade('timeout_rebind',challenge,bad,1)[0],'FAIL')
        for f in (8,9): # Strictly after Host retirement; same frame is ambiguous.
            early=copy.deepcopy(d)
            for r in early['Host']:
                if r['shot']==3 and r['kind']=='End':r['frame']=f
            self.assertEqual(m.grade('timeout_rebind',early,o,1)[0],'NOT_COVERED')
            # A duplicate observation of the pre-retirement acceptance is not a fresh challenge.
            early['Host'].append(dict(early['Host'][2],frame=15))
            self.assertEqual(m.grade('timeout_rebind',early,o,1)[0],'NOT_COVERED')
        for missing in [('A',),('Host',),('A','Host')]:
            with self.subTest(old_native_stop_still_present=missing):
                bad=copy.deepcopy(old_delivered)
                for role in missing:
                    bad[role]=[r for r in bad[role] if not (r['shot']==3 and r['kind']=='End' and r['dir']=='C2H')]
                self.assertEqual(m.grade('timeout_rebind',bad,o,1)[0],'NOT_COVERED')
            with self.subTest(no_old_end=missing):
                bad=copy.deepcopy(challenge)
                for role in missing:bad[role]=[r for r in bad[role] if not (r['shot']==3 and r['kind']=='End')]
                self.assertEqual(m.grade('timeout_rebind',bad,o,1)[0],'NOT_COVERED')
        bad=copy.deepcopy(challenge)
        next(r for r in bad['Host'] if r['shot']==3 and r['kind']=='End')['stream:seq']='3:99'
        self.assertEqual(m.grade('timeout_rebind',bad,o,1)[0],'NOT_COVERED')
        for field,value in [('binding',12),('binding',0),('binding',False),('actualSlot',1)]:
            bad=copy.deepcopy(o);bad['B_gen2'][0]['payload'][field]=value
            self.assertEqual(m.grade('timeout_rebind',d,bad,1)[0],'FAIL')
        bad=copy.deepcopy(o);del bad['B_gen2'][0]['payload']['binding']
        self.assertEqual(m.grade('timeout_rebind',d,bad,1)[0],'FAIL')
        for f in (7,8):
            bad=copy.deepcopy(d);bad['B_gen2'][2]['frame']=f # pre-admission or indistinguishable same frame
            self.assertEqual(m.grade('timeout_rebind',bad,o,1)[0],'FAIL')
        del o['B_gen2'][0];o['B_gen2'].append(event('trio_gen2_result',dict(joined=False)))
        self.assertIn('SEAT_REUSE_UNSUPPORTED',m.grade('timeout_rebind',d,o,1)[1])
        d['B_gen2'].append(old_delivered['B'][-1])
        self.assertEqual(m.grade('timeout_rebind',d,o,1)[0],'FAIL')
    def test_interleaving(self):
        d=data();fresh=data()
        for ls in fresh.values():
            for r in ls:
                r['borrow']=2;r['binding']=43;r['playingId']=98 if r['playingId'] else 0
                if r['dir']=='relay':r['stream:seq']='3:'+str(r['postSeq']+1)
        d['A_gen2']=fresh['A'];d['Host']+=fresh['Host']
        d['B']=d['B'][:3]+fresh['B'][:3]+d['B'][3:]+fresh['B'][3:]
        adm=lambda g:event('trio_gen%d_join'%g,dict(caseId='source_gen',instance='A',generation=g,actorSlot=1,actualSlot=1,binding=41+g),1,7,4)
        o={'A':[adm(1)],'A_gen2':[adm(2)]}
        self.assertEqual(m.grade('source_gen',d,o,1)[0],'PASS')
        # Binding refresh resets the old lane without a StopEvidence row.
        # Its late old End records Playback after Accepted and skips Dispatch.
        rejected=copy.deepcopy(d);rejected['B'][7]['stage']='Playback';del rejected['B'][8]
        self.assertEqual(m.grade('source_gen',rejected,o,1)[0],'PASS')
        # Two old sustained native IDs on ONE borrow, one lifecycle End. The
        # rejected End has neither a startSeq nor a playingId to distinguish voices.
        shared=copy.deepcopy(rejected)
        for role in ('A','Host','B'):
            rr=shared[role]
            starts=[r for r in rr if r['binding']==42 and r['kind']=='StartPlay']
            for r in rr:
                if r['binding']==42 and r['kind']=='End':
                    r['postSeq']=8;r['stream:seq']='3:18'
            at=rr.index(starts[-1])+1
            rr[at:at]=[dict(r,postSeq=7,startSeq=7 if r['startSeq'] else 0,
                             playingId=100 if r['playingId'] else 0,name='Play_loop_2',
                             **{'stream:seq':'3:17'}) for r in starts]
        self.assertEqual(m.grade('source_gen',shared,o,1)[0],'PASS')
        for mutation in ('no rejection','specific first start','new ID twice'):
            with self.subTest(shared_borrow=mutation):
                bad=copy.deepcopy(shared)
                rejection=next(r for r in bad['B'] if r['stage']=='Playback')
                if mutation=='no rejection':bad['B'].remove(rejection)
                elif mutation=='specific first start':rejection['startSeq']=5
                else:bad['B'].append(dict(bad['B'][-1]))
                self.assertNotEqual(m.grade('source_gen',bad,o,1)[0],'PASS')
        # A second old voice has a distinct binding-local start, ID and End.
        another=data()
        for rr in another.values():
            for r in rr:
                r['shot']=23;r['postSeq']+=2;r['startSeq']=7 if r['startSeq'] else 0
                r['playingId']=100 if r['playingId'] else 0
                r['stream:seq']='3:'+str(r['postSeq']+8)
        dual=copy.deepcopy(rejected)
        dual['A']+=another['A'];dual['Host']+=another['Host']
        a0=another['B'][:3];a1=another['B'][3:]
        dual['B'][3:3]=a0
        idx=next(i for i,v in enumerate(dual['B']) if v['binding']==43 and v['kind']=='End')
        dual['B'][idx:idx]=[a1[0],dict(a1[1],stage='Playback')]
        self.assertEqual(m.grade('source_gen',dual,o,1)[0],'PASS')
        mixed=copy.deepcopy(dual);mixed['B'][idx:idx+2]=a1
        self.assertEqual(m.grade('source_gen',mixed,o,1)[0],'PASS')
        for shot in (3,23):
            bad=copy.deepcopy(dual)
            bad['B']=[r for r in bad['B'] if not (r['shot']==shot and r['stage']=='Playback')]
            self.assertNotEqual(m.grade('source_gen',bad,o,1)[0],'PASS')
        bad=copy.deepcopy(dual);bad['B'].append(dict(bad['B'][-1]))
        self.assertEqual(m.grade('source_gen',bad,o,1)[0],'FAIL')
        for mutation in ('old stops new','wrong new ID','double new stop','missing new stop','missing old Playback',
                         'missing old Accepted','unmatched old Host relay','wrong old uplink','old after new stop','old sent by new'):
            with self.subTest(rejected_end=mutation):
                bad=copy.deepcopy(rejected)
                if mutation=='old stops new':
                    bad['B'].insert(8,dict(d['B'][8],playingId=98))
                elif mutation=='wrong new ID':bad['B'][-1]['playingId']=99
                elif mutation=='double new stop':bad['B'].append(dict(bad['B'][-1]))
                elif mutation=='missing new stop':bad['B'].pop()
                elif mutation=='missing old Playback':del bad['B'][7]
                elif mutation=='missing old Accepted':del bad['B'][6]
                elif mutation=='unmatched old Host relay':bad['Host'][3]['stream:seq']='3:99'
                elif mutation=='wrong old uplink':bad['Host'][2]['stream:seq']='3:99'
                elif mutation=='old after new stop':bad['B'].append(bad['B'].pop(7))
                else:bad['A_gen2'].append(bad['A'].pop())
                self.assertNotEqual(m.grade('source_gen',bad,o,1)[0],'PASS')
        for generation in ('A','A_gen2'):
            retry=copy.deepcopy(d);start=retry[generation][0]
            retry[generation].insert(1,dict(start,frame=start['frame']+1)) # .25 s retry, same stream:sequence
            self.assertEqual(m.grade('source_gen',retry,o,1)[0],'PASS')
            retry[generation][1]['stream:seq']='3:20' # independent transmission, not the same packet
            self.assertNotEqual(m.grade('source_gen',retry,o,1)[0],'PASS')
        old=copy.deepcopy(d);old['A']+=old.pop('A_gen2')
        self.assertNotEqual(m.grade('source_gen',old,{'A':o['A']},1)[0],'PASS')
        old['A_gen2']=[]
        self.assertNotEqual(m.grade('source_gen',old,o,1)[0],'PASS') # new process admitted, still both sends old
        wrong=copy.deepcopy(d);wrong['A_gen2'].append(wrong['A'].pop())
        self.assertNotEqual(m.grade('source_gen',wrong,o,1)[0],'PASS') # g1 terminal sent only by replacement
        for role in ('A','A_gen2'):
            for prop,val in [('actualSlot',2),('generation',0),('instance','B'),('binding',99)]:
                bad=copy.deepcopy(o);bad[role][0]['payload'][prop]=val
                self.assertNotEqual(m.grade('source_gen',d,bad,1)[0],'PASS')
            bad=copy.deepcopy(o);bad[role][0]['frame']=10 # send precedes admission
            self.assertNotEqual(m.grade('source_gen',d,bad,1)[0],'PASS')
        d['B'][8]['playingId']=98
        self.assertEqual(m.grade('source_gen',d,o,1)[0],'FAIL')
    def test_competition(self):
        d=data();sample=lambda n,q,o,p:dict(binding=3,target=2,stream=9,next=n,queued=q,ordinary=o,projectile=p)
        o={'Host':[event('trio_service',sample(4,64,3,2),1,8,10),event('trio_service',sample(6,62,2,1),2,10,20),event('trio_service',sample(9,0,0,0),3,15,40)],
           'B':[event('audio_post_attempt',dict(caseId='fairness',actorSlot=1,op='post',executedOriginal=True,playingId=42,emitterComponents=['OwnedAudioEmitter'],eventName='Play_WPN_gun_shot_01'),2,8,15)]}
        self.assertEqual(m.grade('fairness',d,o,1)[0],'NOT_COVERED')
        o['B'].append(event('audio_post_attempt',dict(caseId='fairness',actorSlot=1,op='stop_id',executedOriginal=True,playingId=42),3,12,30))
        self.assertEqual(m.grade('fairness',d,o,1)[0],'PASS')
        o['Host'][1]['payload']['projectile']=0
        self.assertEqual(m.grade('fairness',d,o,1)[0],'NOT_COVERED')
        o['Host'][1]['payload']['projectile']=1;o['B'][0]['payload']['executedOriginal']=False
        self.assertEqual(m.grade('fairness',d,o,1)[0],'NOT_COVERED')

class TestWholeRun(unittest.TestCase):
    def test_late_process_errors(self):
        for case,extra in [('source_gen','A'),('timeout_rebind','B')]:
            with self.subTest(case=case):self.check_generation_errors(case,extra)

    def check_generation_errors(self,case,extra):
        u='a'*32
        labels={'Host-1':'Host','A-1':'A','B-1':'B',extra+'_gen2':extra}
        with tempfile.TemporaryDirectory() as t:
            p=Path(t);(p/'trio.json').write_text(json.dumps(dict(run=u,case=case,
                ids={k:('%032x'%(i+1)) for i,k in enumerate(labels)})))
            for label,role in labels.items():
                net='host' if role=='Host' else 'client'
                (p/(label+'.BepLog')).write_text('[Info : RuntimeDiffProbe] ready')
                q=dict(instance=role,generation=2 if label==extra+'_gen2' else 1,run=u,caseId=case,actorSlot=1)
                (p/(label+'.Events')).write_text('\n'.join(json.dumps(dict(role=net,seq=i,type=k,payload=q)) for i,k in enumerate(['case_begin','case_end'])))
                (p/(label+'.site7_summary.ndjson')).write_text('\n'.join(json.dumps(x) for x in
                    [dict(role=net,type='site7_audio_detail',payload=dict(q,detail='overflow=0')),
                     dict(role=net,type='site7_audio_summary',payload=dict(case=case,slot=1))]))
            m.read_run(p)  # clean, explicitly includes both generations
            for label in labels:
                file=p/(label+'.Events');clean=file.read_text()
                for tag,stage in [('driver_milestone','scenario_failed'),('driver_milestone','driver_error'),
                                  ('runner_error',None),('bepinex_error',None),('scenario_failed',None)]:
                    bad=dict(role='host' if label=='Host-1' else 'client',seq=3,type=tag,payload={'stage':stage})
                    file.write_text(clean+'\n'+json.dumps(bad))
                    with self.assertRaisesRegex(ValueError,label):m.read_run(p)
                for hook,count,fail in [('event_queue',4,True),('event_queue',0,False),('flush_error',0,True)]:
                    file.write_text(clean+'\n'+json.dumps(dict(role='host' if label=='Host-1' else 'client',seq=4,
                                            type='probe_hook_warn',payload=dict(hook=hook,dropped=count))))
                    if fail:
                        with self.assertRaisesRegex(ValueError,label):m.read_run(p)
                    else:m.read_run(p)
                file.write_text(clean)
                log=p/(label+'.BepLog')
                for raw in ['driver_error: probe flush_error: IOException','[Error  : RuntimeDiffProbe] post-seal error','[Fatal  : Unity Log] deleted stream']:
                    log.write_text('[Info : driver] closed\n'+raw)
                    with self.assertRaisesRegex(ValueError,label):m.read_run(p)
                log.write_text('[Info : RuntimeDiffProbe] complete')
            manifest=json.loads((p/'trio.json').read_text());manifest['runnerError']='timed out after seal'
            (p/'trio.json').write_text(json.dumps(manifest))
            with self.assertRaisesRegex(ValueError,'runner_error'):m.read_run(p)
    def test_trio_startup_preconditions(self):
        lab=Path(__file__).resolve().parents[2]
        ps=(lab/'run_e2e_site7_trio.ps1').read_text(encoding='utf-8-sig')
        driver=(lab/'runner/DriverPlugin.cs').read_text(encoding='utf-8-sig')
        self.assertLess(ps.index("$env:ETG_LAB_SWEEP_IDS='92,38'"),ps.index('foreach($n in $names){Start-TrioInstance'))
        self.assertIn("'ETG_LAB_SWEEP_IDS'",ps) # restored on exit
        self.assertIn('if (scenario == "site7_trio") sweepDeadline = SynNow + timeout;',driver.split('void Awake()')[1].split('static void InstallHeadlessGuards')[0])
        self.assertIn('$plan=New-TrioFaultPlan $n $Case;$pn=$plan.outageRole',ps)
        self.assertIn('[R1UdpFaultProxy]::new($pn,0,0,28101,$port,$plan,',ps)
        # BuildOnly exercises this very factory and the real scheduler before return.
        self.assertIn('TRIO_PROXY_MAP_OK A->B B->C',ps)

if __name__=='__main__':unittest.main()
