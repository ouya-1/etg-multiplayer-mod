"""Run small synthetic controls for the Baby Dragun observation parser."""
import json
import pathlib
import subprocess
import sys

root = pathlib.Path(sys.argv[1])
analyzer = pathlib.Path(sys.argv[2])
root.mkdir()
a = 'BABY613-SAMPLE tick=1000 frame=60 role=A instance=1 companion=2 owner=0 seq=12 count=1 rootActive=1 oldProxy=0 part=0,4,1.5,2.5,3.5,0,1,1,1.2,1,8,1,1,1,1,Brave%2FLit,atlas,material tx=0,4,1,2,3,0,1,1,1.2,1\n'
b = 'BABY613-SAMPLE tick=1010 frame=40 role=B instance=1 companion=2 owner=0 seq=12 count=1 rootActive=1 oldProxy=0 part=0,4,1,2,3,0,1,1,1.2,1,8,1,1,1,1,Brave%2FLit,atlas,material\n'
cases = [('paired', a, b, 0), ('missing-client', a, None, 2),
         ('wrong-sequence', a, b.replace('seq=12', 'seq=13'), 2),
         ('missing-part', a, b.split(' part=')[0] + '\n', 2),
         ('missing-material', a.replace('Brave%2FLit,atlas,material', 'MISSING,MISSING,MISSING'),
          b.replace('Brave%2FLit,atlas,material', 'MISSING,MISSING,MISSING'), 2),
         ('pose-difference', a, b.replace('part=0,4,1,2,3,', 'part=0,4,2,2,3,'), 0)]
results = []
for name, host, client, expected in cases:
    folder = root / name
    (folder / 'A').mkdir(parents=True)
    (folder / 'A' / 'realplay.log').write_text(host, encoding='utf-8')
    if client is not None:
        (folder / 'B').mkdir()
        (folder / 'B' / 'realplay.log').write_text(client, encoding='utf-8')
    out = folder / 'result.json'
    command = [sys.executable, '-I', '-B', '-X', 'utf8', str(analyzer), '--run', str(folder), '--out', str(out)]
    run = subprocess.run(command, text=True, encoding='utf-8', capture_output=True, timeout=30)
    (folder / 'stdout.log').write_text(run.stdout, encoding='utf-8')
    (folder / 'stderr.log').write_text(run.stderr, encoding='utf-8')
    data = json.loads(out.read_text(encoding='utf-8')) if out.is_file() else None
    passed = run.returncode == expected and data is not None
    if passed and name == 'paired':
        passed = (data['strictPairs'] == 1 and data['maxPoseDelta']['x'] == 0
                  and data['pairs'][0]['deltaTick_ms'] == 10 and not data['exactDifferences']
                  and data['maxNativeObservationDelta']['x'] == 0.5)
    if passed and name == 'missing-material':
        passed = (data['strictPairs'] == 1 and bool(data['errors'])
                  and all(data['roles'][role]['missingMaterialFields'] ==
                          {'shader': 1, 'texture': 1, 'materialName': 1} for role in ('A', 'B')))
    if passed and name in ('missing-client', 'wrong-sequence', 'missing-part'):
        passed = data['strictPairs'] == 0
    if passed and name == 'pose-difference':
        passed = data['strictPairs'] == 1 and data['maxPoseDelta']['x'] == 1
    results.append({'case': name, 'command': command, 'exit': run.returncode, 'passed': passed})
    print(f'{name}: exit={run.returncode} expected={expected} passed={passed}')
(root / 'result.json').write_text(json.dumps({'results': results}, ensure_ascii=False, indent=2), encoding='utf-8')
raise SystemExit(0 if all(row['passed'] for row in results) else 1)
