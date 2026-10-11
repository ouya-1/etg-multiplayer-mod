"""Validate recorded early-isolation evidence, not an independent memory attestation."""
from collections import Counter
import csv
from pathlib import PureWindowsPath
import re

from verify_pair_results import file_hash, require


STATS = 'Steamworks.SteamUserStats'
STORAGE = 'Steamworks.SteamRemoteStorage'
METHODS = {
    STATS: ('SetStat SetStat UpdateAvgRateStat SetAchievement ClearAchievement StoreStats '
            'IndicateAchievementProgress ResetAllStats FindOrCreateLeaderboard '
            'UploadLeaderboardScore AttachLeaderboardUGC').split(),
    STORAGE: ('FileWrite FileForget FileDelete FileShare SetSyncPlatforms FileWriteStreamOpen '
              'FileWriteStreamWriteChunk FileWriteStreamClose FileWriteStreamCancel SetCloudEnabledForApp '
              'UGCDownload PublishWorkshopFile CreatePublishedFileUpdateRequest UpdatePublishedFileFile '
              'UpdatePublishedFilePreviewFile UpdatePublishedFileTitle UpdatePublishedFileDescription '
              'UpdatePublishedFileVisibility UpdatePublishedFileTags CommitPublishedFileUpdate DeletePublishedFile '
              'SubscribePublishedFile UnsubscribePublishedFile UpdatePublishedFileSetChangeDescription '
              'UpdateUserPublishedItemVote PublishVideo SetUserPublishedFileAction UGCDownloadToLocation').split(),
}


def validate_receipt(lines, counters):
    require(len(lines) == 39 and len(set(lines)) == 39, 'incomplete or duplicate platform receipt')
    found = []
    for line in lines:
        match = re.fullmatch(r'\S+ (Steamworks\.SteamUserStats|Steamworks\.SteamRemoteStorage)::(\w+)\(.*\)', line)
        require(match is not None, 'malformed platform receipt')
        found.append(match.groups())
    expected = Counter((kind, name) for kind, names in METHODS.items() for name in names)
    require(Counter(found) == expected, 'platform API coverage differs')
    require(set(counters) == {'selfChecks', STATS, STORAGE}, 'platform counters missing or unknown')
    require(all(type(value) is int and 0 <= value <= 0x7fffffffffffffff for value in counters.values()),
            'invalid platform counter')
    require(counters['selfChecks'] == 39 and counters[STATS] >= 11 and counters[STORAGE] >= 28,
            'platform self-check evidence incomplete')


def pairs(path, header=False):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        rows = list(csv.reader(stream, delimiter='\t'))
    if header:
        require(bool(rows) and rows.pop(0) == ['type', 'blockedCalls'], 'invalid platform counter header')
    require(all(len(row) == 2 for row in rows), 'invalid isolation evidence row')
    require(len({row[0] for row in rows}) == len(rows), 'duplicate isolation evidence key')
    return dict(rows)


def audit(root, record):
    require(type(record.get('platformIsolationVersion')) is int and record['platformIsolationVersion'] == 1,
            'missing supported early platform isolation')
    require(record.get('isolationOnly') is False, 'startup-only run is not gameplay evidence')
    result = {'version': 1, 'roles': {}}
    for role in ('A', 'B'):
        folder = root / role
        paths = {name: folder / name for name in (
            'platform-preloader.txt', 'platform-isolation.tsv', 'save-preloader.txt', 'isolation.tsv')}
        receipt = paths['platform-preloader.txt'].read_text(encoding='utf-8-sig').splitlines()
        counters = {key: int(value) for key, value in pairs(paths['platform-isolation.tsv'], True).items()}
        validate_receipt(receipt, counters)
        evidence = pairs(paths['isolation.tsv'])
        require(evidence.get('preloaderSaveRedirect') == 'True' and evidence.get('runtimeSaveRedirect') == 'True',
                'missing early save redirect evidence')
        for key, name in (('save', 'save'), ('legacy', 'save-legacy')):
            require(PureWindowsPath(evidence.get(key, '')) == PureWindowsPath(str(folder.resolve() / name)),
                    'isolated save path mismatch')
        require(PureWindowsPath(paths['save-preloader.txt'].read_text(encoding='utf-8-sig'))
                == PureWindowsPath(evidence['save']), 'early save receipt mismatch')
        result['roles'][role] = {'blockedCallsIncludingSelfChecks': counters,
                                'hashes': {name: file_hash(path) for name, path in paths.items()}}
    return result
