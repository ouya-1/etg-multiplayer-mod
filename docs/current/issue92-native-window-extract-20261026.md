# #92 原生双端窗最小证据抽取（t1–t9）

原始 `build/issue92-native-20261026-t*/` 已按仓库清理规则退役（见文末），本文件保留判断所需的逐行读数。

## t1

- wrapper: status=`INCOMPLETE(compile-or-runner-error)` transport=False presentation=False

### A  (8513 lines)

```
BOSS-FIXTURE evidence role=A line1Room=0 line2Gather=0 line3IntroCardBar=0 line4Kill=0 all=0 observerFinalized=0 teardown=skipped:not-registered snapshots=1 finalSnapshots=0 status=INVALID(fixture:elevator-unavailable)
```

### B  (2088 lines)

```
-- exceptions --
IndexOutOfRangeException: Array index is out of range.
```

## t2

- wrapper: status=`INCOMPLETE(compile-or-runner-error)` transport=False presentation=False

### A  (21303 lines)

```
BOSS-FIXTURE DRAGUN-RESULT role=A samples=349 fields=29 phases(intro/near-death/death/retire)=1100 product=6ce5a85290bc4fc2(assembly RealPlayProbe.dll 5427712B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=8729 endFrame=10210 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=69
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=280 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=27 transitionFrames=6 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-N5 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3 missing=[4] verdict=INCOMPLETE(phase-absent:4) fields=29 concrete=17 phaseAbsent=12 inputMissing=0 n5=phase-absent:5
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=1 retire=1
BOSS-FIXTURE intro seen=1 start=8729 end=10210 card=0 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
```

### B  (25234 lines)

```
BOSS-FIXTURE intro seen=1 start=6303 end=6970 card=1 bar=1 clientFrames=667 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-RESULT role=B samples=346 fields=17 phases(intro/near-death/death/retire)=1100 product=6ce5a85290bc4fc2(assembly RealPlayProbe.dll 5427712B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 clientPhases=4 clientIntroSprites=1 clientIntroFrames=345 clientIntroDummyId=256
BOSS-FIXTURE DRAGUN-N2 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-N3 clientTransitionFrames=321 clientTransitionDummyId=22 clientWhiteFlashMin=1.00 clientAmbientMin=0.76 clientAmbientMax=0.76
BOSS-FIXTURE DRAGUN-N4 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-N5 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=B required=1,2,3,4 present=1,3 missing=[2,4] verdict=INCOMPLETE(phase-absent:2,4) fields=17 concrete=9 phaseAbsent=8 inputMissing=0 n5=phase-absent:5
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=1 nearDeath=0 death=1 retire=1
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=0 all=0 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INVALID(route-step:0:floor-mismatch)
```

## t4

- wrapper: status=`INCOMPLETE(compile-or-runner-error)` transport=False presentation=False

### A  (30376 lines)

```
BOSS-FIXTURE intro seen=1 start=11036 end=15295 card=0 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
BOSS-FIXTURE boss health zero frame=39062 gun=成长之枪 gunId=338 gunShots=1 dodges=0 fightSeconds=95.6
Dragun death bridge published: id=1467120551 revision=1
```

### B  (48550 lines)

```
BOSS-FIXTURE intro seen=1 start=6856 end=8482 card=1 bar=1 clientFrames=1626 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-CLIENT-DEATH role=B frame=29978 via=healthHaver
Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=0 all=0 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INVALID(route-step:0:floor-mismatch)
```

## t5

- wrapper: status=`INCOMPLETE(native-transport-or-runner)` transport=False presentation=False

### A  (29624 lines)

```
BOSS-FIXTURE intro seen=1 start=9990 end=13884 card=0 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
BOSS-FIXTURE boss health zero frame=35365 gun=成长之枪 gunId=338 gunShots=1 dodges=0 fightSeconds=92.4
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=0 line4Kill=1 all=0 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(four-lines)
```

### B  (48571 lines)

```
BOSS-FIXTURE intro seen=1 start=6990 end=8680 card=1 bar=1 clientFrames=1690 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-CLIENT-DEATH role=B frame=28652
Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
Dragun death bridge replayed: id=1467120551 revision=1
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-presentation-not-implemented)
```

## t6

- wrapper: status=`INCOMPLETE(native-transport-or-runner)` transport=False presentation=False

### A  (31694 lines)

```
BOSS-FIXTURE intro seen=1 start=10920 end=15382 card=0 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
BOSS-FIXTURE boss health zero frame=38269 gun=成长之枪 gunId=338 gunShots=1 dodges=0 fightSeconds=94.3
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=0 line4Kill=1 all=0 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(four-lines)
```

### B  (52540 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-399972 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
```

## t7

- wrapper: status=`INCOMPLETE(native-transport-or-runner)` transport=False presentation=False

### A  (25535 lines)

```
BOSS-FIXTURE intro seen=1 start=9374 end=12798 card=0 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
BOSS-FIXTURE boss health zero frame=30034 gun=成长之枪 gunId=338 gunShots=1 dodges=0 fightSeconds=72.4
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=A samples=540 fields=29 phases(intro/near-death/death/retire)=1111 product=63bbca53519d7ebc(assembly RealPlayProbe.dll 5430784B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=9374 endFrame=12798 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=76
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=443 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=244 transitionFrames=18 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0
BOSS-FIXTURE DRAGUN-N5 hostRetired=1 ambientRestoredDelta=0.106 samples=540
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=0 line4Kill=1 all=0 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(four-lines)
```

### B  (49788 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA id=-400452 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
```

## t8

- wrapper: status=`INCOMPLETE(native-presentation-not-implemented)` transport=True presentation=False

### A  (43233 lines)

```
BOSS-FIXTURE intro seen=1 start=10608 end=14892 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
BOSS-FIXTURE boss health zero frame=30142 gun=成长之枪 gunId=338 gunShots=1 dodges=0 fightSeconds=172.1
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=A samples=437 fields=29 phases(intro/near-death/death/retire)=1111 product=825bb73dd060c265(assembly RealPlayProbe.dll 5431296B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=10608 endFrame=14892 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=76
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=341 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=250 transitionFrames=18 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0
BOSS-FIXTURE DRAGUN-N5 hostRetired=1 ambientRestoredDelta=0.106 samples=437
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

### B  (38940 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-399554 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
```

## t9

- wrapper: status=`INCOMPLETE(native-presentation-not-implemented)` transport=True presentation=False

### A  (42977 lines)

```
BOSS-FIXTURE intro seen=1 start=10979 end=15550 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
BOSS-FIXTURE boss health zero frame=30766 gun=成长之枪 gunId=338 gunShots=1 dodges=0 fightSeconds=173.8
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=A samples=442 fields=29 phases(intro/near-death/death/retire)=1111 product=3a24c6c637b83bb3(assembly RealPlayProbe.dll 5431808B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=10979 endFrame=15550 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=76
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=345 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=252 transitionFrames=18 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0
BOSS-FIXTURE DRAGUN-N5 hostRetired=1 ambientRestoredDelta=0.106 samples=442
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

### B  (38874 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA wireId=-1 instanceId=-400160 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE intro seen=1 start=6837 end=8518 card=1 bar=1 clientFrames=1681 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-CLIENT-DEATH role=B frame=23851
Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
Dragun death bridge replayed: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=B samples=430 fields=17 phases(intro/near-death/death/retire)=1111 product=3a24c6c637b83bb3(assembly RealPlayProbe.dll 5431808B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 clientPhases=4 clientIntroSprites=1 clientIntroFrames=408 clientIntroDummyId=256
BOSS-FIXTURE DRAGUN-N2 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-N3 clientTransitionFrames=384 clientTransitionDummyId=12 clientWhiteFlashMin=0.00 clientAmbientMin=0.76 clientAmbientMax=0.76
BOSS-FIXTURE DRAGUN-N4 clientFadeMin=0.00 clientDeathSeen=1
BOSS-FIXTURE DRAGUN-N5 clientRetired=1 clientAmbientRestoredDelta=0.000 clientSamples=430
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=B required=1,2,3,4 present=1,3,4,5 missing=[2] verdict=INCOMPLETE(phase-absent:2) fields=17 concrete=14 phaseAbsent=3 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=1 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```


## 清理记录（本轮）

| 项 | 值 |
| --- | --- |
| 退役范围 | `build/issue92-native-20261026-{t1,t2,t4,t5,t6,t7,t8}/`（已结束的整窗运行副本，含两端 `player.log`、截图、生成对象表、编译产物） |
| 清理前占用 | 8,385,944,456 B（约 7.81 GiB） |
| 保留 | `t9`、`t10`（活跃候选窗口）、本抽取文件、逐窗判定已写入 `issue92-dragun-native-20261026.md` |
| 未清理 | `build/issue92-native-20261026-t9`、`-t10`：当前基线/活跃候选，收单前仍需回读 |
| 删除依据 | 仓库清理规则：已结束测试的原始日志、重复源码/程序集与可再生缓存可直接删除；旧完整回放可失效，但不得把未运行的检查记作通过 |

原始整窗删除后，`player.log` 的行号级内容不再可重放；本抽取只保留判断 N1–N5 所需的读数行与异常行。

## t10

- wrapper: status=`INCOMPLETE(native-presentation-not-implemented)` transport=True presentation=False product=BD4ECD7E1DDDEA0C…

### A (44922 lines)

```
BOSS-FIXTURE intro seen=1 start=10812 end=15414 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=A samples=441 fields=29 phases(intro/near-death/death/retire)=1111 product=ffcec24e3eb43f8d(assembly RealPlayProbe.dll 5431808B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=10812 endFrame=15414 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=76
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=345 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=249 transitionFrames=18 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0
BOSS-FIXTURE DRAGUN-N5 hostRetired=1 ambientRestoredDelta=0.106 samples=441
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

### B (35928 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA wireId=27 instanceId=-399070 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE intro seen=1 start=6710 end=8442 card=1 bar=1 clientFrames=1732 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-CLIENT-DEATH role=B frame=21170 via=healthHaver
Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
Dragun death bridge replayed: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=B samples=430 fields=17 phases(intro/near-death/death/retire)=1111 product=ffcec24e3eb43f8d(assembly RealPlayProbe.dll 5431808B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 clientPhases=4 clientIntroSprites=1 clientIntroFrames=408 clientIntroDummyId=256
BOSS-FIXTURE DRAGUN-N2 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-N3 clientTransitionFrames=384 clientTransitionDummyId=12 clientWhiteFlashMin=0.00 clientAmbientMin=0.76 clientAmbientMax=0.76
BOSS-FIXTURE DRAGUN-N4 clientFadeMin=0.00 clientDeathSeen=1
BOSS-FIXTURE DRAGUN-N5 clientRetired=1 clientAmbientRestoredDelta=0.000 clientSamples=430
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=B required=1,2,3,4 present=1,3,4,5 missing=[2] verdict=INCOMPLETE(phase-absent:2) fields=17 concrete=14 phaseAbsent=3 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=1 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

## t11

- wrapper: status=`INCOMPLETE(native-presentation-not-implemented)` transport=True presentation=False product=BD4ECD7E1DDDEA0C…

### A (43725 lines)

```
BOSS-FIXTURE intro seen=1 start=11645 end=16550 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=A samples=442 fields=29 phases(intro/near-death/death/retire)=1111 product=ab92154e87f94185(assembly RealPlayProbe.dll 5432832B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=11645 endFrame=16550 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=77
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=345 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=255 transitionFrames=19 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0
BOSS-FIXTURE DRAGUN-N5 hostRetired=1 ambientRestoredDelta=0.106 samples=442
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

### B (40032 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA wireId=27 instanceId=-400150 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE intro seen=1 start=7292 end=9000 card=1 bar=1 clientFrames=1708 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-CLIENT-DEATH role=B frame=24777
Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
Dragun death bridge replayed: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=B samples=432 fields=17 phases(intro/near-death/death/retire)=1111 product=ab92154e87f94185(assembly RealPlayProbe.dll 5432832B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 clientPhases=4 clientIntroSprites=1 clientIntroFrames=410 clientIntroDummyId=256
BOSS-FIXTURE DRAGUN-N2 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-N3 clientTransitionFrames=386 clientTransitionDummyId=12 clientWhiteFlashMin=0.00 clientAmbientMin=0.76 clientAmbientMax=0.76
BOSS-FIXTURE DRAGUN-N4 clientFadeMin=0.00 clientDeathSeen=1
BOSS-FIXTURE DRAGUN-N5 clientRetired=1 clientAmbientRestoredDelta=0.000 clientSamples=432
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=B required=1,2,3,4 present=1,3,4,5 missing=[2] verdict=INCOMPLETE(phase-absent:2) fields=17 concrete=14 phaseAbsent=3 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=1 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

## t12

- wrapper: status=`INCOMPLETE(native-presentation-not-implemented)` transport=True presentation=False product=BD4ECD7E1DDDEA0C…

### A (41757 lines)

```
BOSS-FIXTURE intro seen=1 start=11031 end=15561 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=A samples=438 fields=29 phases(intro/near-death/death/retire)=1111 product=f1f7138441c72f19(assembly RealPlayProbe.dll 5432832B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=11031 endFrame=15561 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=75
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=343 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=252 transitionFrames=18 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0
BOSS-FIXTURE DRAGUN-N5 hostRetired=1 ambientRestoredDelta=0.106 samples=438
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

### B (41745 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA wireId=27 instanceId=-402162 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE intro seen=1 start=7681 end=9611 card=1 bar=1 clientFrames=1930 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-CLIENT-DEATH role=B frame=26571
Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
Dragun death bridge replayed: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=B samples=428 fields=17 phases(intro/near-death/death/retire)=1111 product=f1f7138441c72f19(assembly RealPlayProbe.dll 5432832B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 clientPhases=4 clientIntroSprites=1 clientIntroFrames=407 clientIntroDummyId=256
BOSS-FIXTURE DRAGUN-N2 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-N3 clientTransitionFrames=383 clientTransitionDummyId=12 clientWhiteFlashMin=0.00 clientAmbientMin=0.76 clientAmbientMax=0.76
BOSS-FIXTURE DRAGUN-N4 clientFadeMin=0.00 clientDeathSeen=1
BOSS-FIXTURE DRAGUN-N5 clientRetired=1 clientAmbientRestoredDelta=0.000 clientSamples=428
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=B required=1,2,3,4 present=1,3,4,5 missing=[2] verdict=INCOMPLETE(phase-absent:2) fields=17 concrete=14 phaseAbsent=3 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=1 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

## t13

- wrapper: status=`INCOMPLETE(native-presentation-not-implemented)` transport=True presentation=False product=BD4ECD7E1DDDEA0C…

### A (41388 lines)

```
BOSS-FIXTURE intro seen=1 start=10932 end=15362 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=A samples=440 fields=29 phases(intro/near-death/death/retire)=1111 product=f6ae357566470a03(assembly RealPlayProbe.dll 5433344B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=10932 endFrame=15362 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=76
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=343 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=253 transitionFrames=19 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0
BOSS-FIXTURE DRAGUN-N5 hostRetired=1 ambientRestoredDelta=0.106 samples=440
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

### B (40056 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA wireId=27 instanceId=-402342 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE intro seen=1 start=7758 end=9656 card=1 bar=1 clientFrames=1898 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-CLIENT-DEATH role=B frame=25688
Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
Dragun death bridge replayed: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=B samples=429 fields=17 phases(intro/near-death/death/retire)=1111 product=f6ae357566470a03(assembly RealPlayProbe.dll 5433344B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 clientPhases=4 clientIntroSprites=1 clientIntroFrames=407 clientIntroDummyId=256
BOSS-FIXTURE DRAGUN-N2 unobserved(phase-absent)
BOSS-FIXTURE DRAGUN-N3 clientTransitionFrames=383 clientTransitionDummyId=12 clientWhiteFlashMin=0.00 clientAmbientMin=0.76 clientAmbientMax=0.76
BOSS-FIXTURE DRAGUN-N4 clientFadeMin=0.00 clientDeathSeen=1
BOSS-FIXTURE DRAGUN-N5 clientRetired=1 clientAmbientRestoredDelta=0.000 clientSamples=429
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=B required=1,2,3,4 present=1,3,4,5 missing=[2] verdict=INCOMPLETE(phase-absent:2) fields=17 concrete=14 phaseAbsent=3 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=1 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

## t14

- wrapper: status=`NATIVE_OBSERVED_REVIEW_REQUIRED` transport=True presentation=True product=BD4ECD7E1DDDEA0C…

### A (45871 lines)

```
BOSS-FIXTURE intro seen=1 start=11759 end=16801 card=1 bar=1 clientFrames=0 clientSprites=0 clientPhases=0
Dragun death bridge published: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=A samples=444 fields=29 phases(intro/near-death/death/retire)=1111 product=89dc65a9a7c00444(assembly RealPlayProbe.dll 5434368B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 introSeen=1 startFrame=11759 endFrame=16801 hostIntroClip=intro hostIntroDummyId=340 hostBodyOffFrames=77
BOSS-FIXTURE DRAGUN-N2 hostBodyClip=body_idle hostBodyOnFrames=346 crackMax=1.00 charMax=1.00
BOSS-FIXTURE DRAGUN-N3 nearDeathFrames=258 transitionFrames=19 transitionClip=blank transitionDummyId=37 whiteFlashMin=0.00 ambientFirst=0.81 ambientMax=0.92
BOSS-FIXTURE DRAGUN-N4 hostDead=1 deathClip=die deathDummyId=4 crackMax=1.00 deathFadeMin=0.00 deathView=0 bridgeTerminal=0 hpFirst=3817.8 hpLast=0.0
BOSS-FIXTURE DRAGUN-N5 hostRetired=1 ambientRestoredDelta=0.106 samples=444
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

### B (41009 lines)

```
BOSS-FIXTURE DRAGUN-REPLICA wireId=27 instanceId=-400380 guid=465da2bb086a4a88a803f79fe3a27677 evidence=introDoer,controller,collection:Boss_DraGun_Collection alive=1
BOSS-FIXTURE intro seen=1 start=7387 end=9204 card=1 bar=1 clientFrames=1817 clientSprites=1 clientPhases=4
BOSS-FIXTURE DRAGUN-CLIENT-DEATH role=B frame=25626
Environment state id=1467120551 kind=7 status=5 revision=1 pos=(96.0, 291.0)
Dragun death bridge replayed: id=1467120551 revision=1
BOSS-FIXTURE DRAGUN-RESULT role=B samples=432 fields=17 phases(intro/near-death/death/retire)=1111 product=89dc65a9a7c00444(assembly RealPlayProbe.dll 5434368B) room=DraGunRoom01@96,273
BOSS-FIXTURE DRAGUN-N1 clientPhases=4 clientIntroSprites=1 clientIntroFrames=411 clientIntroDummyId=256
BOSS-FIXTURE DRAGUN-N2 clientBodyOnFrames=347 clientBodyOffFrames=64 clientCrackMax=48353.97
BOSS-FIXTURE DRAGUN-N3 clientTransitionFrames=387 clientTransitionDummyId=12 clientWhiteFlashMin=0.00 clientAmbientMin=0.76 clientAmbientMax=0.76
BOSS-FIXTURE DRAGUN-N4 clientFadeMin=0.00 clientDeathSeen=1
BOSS-FIXTURE DRAGUN-N5 clientRetired=1 clientAmbientRestoredDelta=0.000 clientSamples=432
BOSS-FIXTURE DRAGUN-WINDOW-PHASES role=B required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=17 concrete=17 phaseAbsent=0 inputMissing=0 n5=observed
BOSS-FIXTURE DRAGUN-PHASE-ABSENT intro=0 body=0 nearDeath=0 death=0 retire=0
BOSS-FIXTURE evidence role=B line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1 observerFinalized=1 teardown=ran snapshots=11 finalSnapshots=1 status=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)
```

## 清理记录（第二轮，收单后）

| 项 | 值 |
| --- | --- |
| 退役范围 | `build/issue92-native-20261026-{t9,t10,t11,t12,t13,t14}`（收单后已无用途的整窗，含两端 `player.log`、2098 张/端截图、生成对象表、编译产物） |
| 清理前占用 | 8,347.6 MB |
| 清理后 | 0 B（`build/` 内不再保留 #92 整窗） |
| 保留 | 本抽取文件、`issue92-dragun-native-20261026.md` 的逐窗判定与 t14 收单读数、`run.ps1`/`fixture.json`/gate 等工作输入 |
| 未清理 | 无（本轮进程已全部退出，`EtG` 进程数=0） |
| 说明 | 整窗删除后 `player.log` 行号级回放失效；t14 的判定所需的 N1–N5 行与桥同步行已逐字保留在上文与取证文档 §7 |

累计（两轮）：8,385,944,456 B + 8,347.6 MB → 0 B，合计回收约 **15.2 GB**。
