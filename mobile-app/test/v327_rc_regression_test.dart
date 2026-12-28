import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/models/blocked_log.dart';
import 'package:kidguard_parent/models/global_config.dart';
import 'package:kidguard_parent/services/firestore_service.dart';
import 'package:kidguard_parent/services/update_check_service.dart';

/// Exact v3.2.4 APK selection logic (from git tag v3.2.4) for upgrade compatibility verification.
Map<String, dynamic>? _selectApkV324(
  List<Map<String, dynamic>> assets, {
  required bool preferPublicApk,
}) {
  Map<String, dynamic>? findByName(String target) {
    final targetLower = target.toLowerCase();
    for (final asset in assets) {
      final name = (asset['name'] as String? ?? '').trim().toLowerCase();
      if (name == targetLower) return asset;
    }
    return null;
  }

  if (preferPublicApk) {
    return findByName('KidGuard-Parent-Public.apk') ??
        findByName('KidGuard-Parent.apk') ??
        assets.cast<Map<String, dynamic>?>().firstWhere(
              (a) => (a?['name'] as String? ?? '').toLowerCase().endsWith('.apk'),
              orElse: () => null,
            );
  }
  return findByName('KidGuard-Parent.apk') ??
      findByName('KidGuard-Parent-Public.apk') ??
      assets.cast<Map<String, dynamic>?>().firstWhere(
            (a) => (a?['name'] as String? ?? '').toLowerCase().endsWith('.apk'),
            orElse: () => null,
          );
}

/// Exact v3.2.5 APK selection logic (from git tag v3.2.5) for upgrade compatibility verification.
Map<String, dynamic>? _selectApkV325(
  List<Map<String, dynamic>> assets, {
  required bool preferPublicApk,
  required List<String> preferredAbis,
}) {
  Map<String, dynamic>? findByName(String target) {
    final targetLower = target.toLowerCase();
    for (final asset in assets) {
      final name = (asset['name'] as String? ?? '').trim().toLowerCase();
      if (name == targetLower) return asset;
    }
    return null;
  }

  final basePrefix = preferPublicApk
      ? 'KidGuard-Parent-Public'
      : 'KidGuard-Parent';
  final fallbackPrefix = preferPublicApk
      ? 'KidGuard-Parent'
      : 'KidGuard-Parent-Public';

  for (final prefix in <String>[basePrefix, fallbackPrefix]) {
    for (final abi in preferredAbis) {
      final suffix = UpdateCheckService.abiAssetSuffixFor(abi);
      if (suffix != null) {
        final abiApk = findByName('$prefix-$suffix.apk');
        if (abiApk != null) return abiApk;
      }
    }
    final universalApk = findByName('$prefix.apk');
    if (universalApk != null) return universalApk;
  }
  for (final asset in assets) {
    final name = (asset['name'] as String? ?? '').trim().toLowerCase();
    if (name.endsWith('.apk')) return asset;
  }
  return null;
}

void main() {
  group('P1-01 End-to-end GitHub Release JSON -> UpdateCheckService.evaluateReleaseJson', () {
    const fakeArm64Hash =
        'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa';
    const fakeUnivHash =
        'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb';

    Map<String, dynamic> buildReleaseJson({
      required String tagName,
      String? releaseName,
      String? body,
      String versionForAssets = '3.2.6',
    }) {
      return <String, dynamic>{
        'tag_name': tagName,
        'name': releaseName ?? 'KidGuard $tagName',
        'html_url': 'https://github.com/kazumi27861/KidGuard/releases/tag/$tagName',
        'body': body ?? '',
        'assets': <Map<String, dynamic>>[
          {
            'name': 'KidGuard-Parent-Public-v$versionForAssets-arm64.apk',
            'browser_download_url':
                'https://example.invalid/KidGuard-Parent-Public-v$versionForAssets-arm64.apk',
            'size': 29800000,
          },
          {
            'name': 'KidGuard-Parent-Public-v$versionForAssets-universal.apk',
            'browser_download_url':
                'https://example.invalid/KidGuard-Parent-Public-v$versionForAssets-universal.apk',
            'size': 73400000,
          },
          {
            'name': 'SHA256SUMS.txt',
            'browser_download_url': 'https://example.invalid/SHA256SUMS.txt',
            'size': 256,
          },
        ],
      };
    }

    Future<String?> fakeFetchSums(String _) async => '''
$fakeArm64Hash  KidGuard-Parent-Public-v3.2.6-arm64.apk
$fakeUnivHash  KidGuard-Parent-Public-v3.2.6-universal.apk
$fakeArm64Hash  KidGuard-Parent-Public-v3.2.7-arm64.apk
$fakeUnivHash  KidGuard-Parent-Public-v3.2.7-universal.apk
''';

    test('3.2.6+17 -> 3.2.6+18 via release metadata reports update available', () async {
      final result = await UpdateCheckService.evaluateReleaseJson(
        buildReleaseJson(
          tagName: 'v3.2.6',
          body: '## KidGuard v3.2.6 (PC v3.2.6 | Android v3.2.6+18)',
          versionForAssets: '3.2.6',
        ),
        installedVersion: '3.2.6+17',
        preferPublicApk: true,
        preferredAbis: const ['arm64-v8a'],
        fetchText: fakeFetchSums,
      );

      expect(result.hasUpdate, isTrue);
      expect(result.latestVersion, '3.2.6');
      expect(result.latestComparisonVersion, '3.2.6+18');
      expect(result.apkAssetName, 'KidGuard-Parent-Public-v3.2.6-arm64.apk');
      expect(result.expectedSha256, fakeArm64Hash);
    });

    test('3.2.6+18 -> 3.2.6+18 reports no update', () async {
      final result = await UpdateCheckService.evaluateReleaseJson(
        buildReleaseJson(
          tagName: 'v3.2.6',
          body: 'Android v3.2.6+18',
          versionForAssets: '3.2.6',
        ),
        installedVersion: '3.2.6+18',
        preferPublicApk: true,
        preferredAbis: const ['arm64-v8a'],
        fetchText: fakeFetchSums,
      );

      expect(result.hasUpdate, isFalse);
      expect(result.latestComparisonVersion, '3.2.6+18');
    });

    test('3.2.6+18 -> 3.2.6+17 reports no update (downgrade prevented)', () async {
      final result = await UpdateCheckService.evaluateReleaseJson(
        buildReleaseJson(
          tagName: 'v3.2.6+17',
          versionForAssets: '3.2.6',
        ),
        installedVersion: '3.2.6+18',
        preferPublicApk: true,
        preferredAbis: const ['arm64-v8a'],
        fetchText: fakeFetchSums,
      );

      expect(result.hasUpdate, isFalse);
      expect(result.latestComparisonVersion, '3.2.6+17');
    });

    test('3.2.6+18 -> 3.2.7+19 reports update available', () async {
      final result = await UpdateCheckService.evaluateReleaseJson(
        buildReleaseJson(
          tagName: 'v3.2.7',
          body: 'KidGuard v3.2.7 (Android v3.2.7+19)',
          versionForAssets: '3.2.7',
        ),
        installedVersion: '3.2.6+18',
        preferPublicApk: true,
        preferredAbis: const ['arm64-v8a'],
        fetchText: fakeFetchSums,
      );

      expect(result.hasUpdate, isTrue);
      expect(result.latestVersion, '3.2.7');
      expect(result.latestComparisonVersion, '3.2.7+19');
      expect(result.apkAssetName, 'KidGuard-Parent-Public-v3.2.7-arm64.apk');
    });

    test('3.2.6+18 -> v3.2.6 tag without +build metadata reports no false update', () async {
      final result = await UpdateCheckService.evaluateReleaseJson(
        buildReleaseJson(
          tagName: 'v3.2.6',
          body: 'Plain release notes without build number',
          versionForAssets: '3.2.6',
        ),
        installedVersion: '3.2.6+18',
        preferPublicApk: true,
        preferredAbis: const ['arm64-v8a'],
        fetchText: fakeFetchSums,
      );

      expect(result.hasUpdate, isFalse);
      expect(result.latestVersion, '3.2.6');
      expect(result.latestComparisonVersion, '3.2.6');
    });
  });

  group('P1-02 Backward compatibility matrix across v3.2.4, v3.2.5, and v3.2.6/v3.2.7', () {
    final v327PublicAssets = <Map<String, dynamic>>[
      {'name': 'KidGuard-Parent-Public-v3.2.7-arm64.apk', 'size': 29800000},
      {'name': 'KidGuard-Parent-Public-v3.2.7-universal.apk', 'size': 73400000},
      {'name': 'KidGuard-Parent-Public-arm64.apk', 'size': 29800000},
      {'name': 'KidGuard-Parent-Public.apk', 'size': 73400000},
    ];
    final reversedAssets = v327PublicAssets.reversed.toList(growable: false);

    for (final entry in <String, List<Map<String, dynamic>>>{
      'normal order': v327PublicAssets,
      'reversed order': reversedAssets,
    }.entries) {
      test('selects compatible APK for all 3 updater versions in ${entry.key}', () {
        final assets = entry.value;

        // v3.2.4 updater always resolves to Universal alias `KidGuard-Parent-Public.apk`
        expect(
          _selectApkV324(assets, preferPublicApk: true)?['name'],
          'KidGuard-Parent-Public.apk',
        );

        // v3.2.5 updater: ARM64 -> arm64 alias; ARMv7 & x86_64 -> Universal alias (never ARM64!)
        expect(
          _selectApkV325(
            assets,
            preferPublicApk: true,
            preferredAbis: const ['arm64-v8a', 'armeabi-v7a'],
          )?['name'],
          'KidGuard-Parent-Public-arm64.apk',
        );
        expect(
          _selectApkV325(
            assets,
            preferPublicApk: true,
            preferredAbis: const ['armeabi-v7a'],
          )?['name'],
          'KidGuard-Parent-Public.apk',
        );
        expect(
          _selectApkV325(
            assets,
            preferPublicApk: true,
            preferredAbis: const ['x86_64'],
          )?['name'],
          'KidGuard-Parent-Public.apk',
        );

        // v3.2.6/v3.2.7 updater: ARM64 -> versioned ARM64; ARMv7 & x86_64 -> versioned Universal
        expect(
          UpdateCheckService.selectApkAsset(
            assets,
            preferPublicApk: true,
            preferredAbis: const ['arm64-v8a', 'armeabi-v7a'],
            releaseVersion: '3.2.7',
          )?['name'],
          'KidGuard-Parent-Public-v3.2.7-arm64.apk',
        );
        expect(
          UpdateCheckService.selectApkAsset(
            assets,
            preferPublicApk: true,
            preferredAbis: const ['armeabi-v7a'],
            releaseVersion: '3.2.7',
          )?['name'],
          'KidGuard-Parent-Public-v3.2.7-universal.apk',
        );
        expect(
          UpdateCheckService.selectApkAsset(
            assets,
            preferPublicApk: true,
            preferredAbis: const ['x86_64'],
            releaseVersion: '3.2.7',
          )?['name'],
          'KidGuard-Parent-Public-v3.2.7-universal.apk',
        );
      });
    }
  });

  group('P2-01 BlockedLogsPaginationTracker boundary consistency', () {
    BlockedLog makeLog(int seq, DateTime ts) => BlockedLog(
          id: 'log_${seq.toString().padLeft(4, '0')}',
          deviceId: 'pc_1',
          deviceName: 'PC-1',
          domain: 'site$seq.example',
          category: 'Người lớn',
          timestamp: ts,
        );

    final baseTime = DateTime.utc(2026, 12, 28, 12, 0, 0);

    List<BlockedLog> makeSeries(int count, {int startSeq = 1, int offsetSeconds = 0}) {
      // Higher seq = newer timestamp
      return List<BlockedLog>.generate(count, (i) {
        final seq = startSeq + count - 1 - i;
        return makeLog(seq, baseTime.add(Duration(seconds: seq + offsetSeconds)));
      });
    }

    for (final insertCount in const <int>[1, 5, 20]) {
      test('preserves boundary records when $insertCount new log(s) arrive after loading 40 records', () {
        final tracker = BlockedLogsPaginationTracker(pageSize: 20);
        // Initial 40 logs: seq 40..21 (page 1) and seq 20..1 (page 2)
        final initial40 = makeSeries(40, startSeq: 1);
        final page1 = initial40.sublist(0, 20); // seq 40..21
        final page2 = initial40.sublist(20, 40); // seq 20..1

        final gen = tracker.generation;
        expect(tracker.applyLiveSnapshot(page1).length, 20);
        expect(tracker.applyOlderPage(page2, generation: gen), isTrue);
        expect(tracker.currentMergedLogs.length, 40);

        // Insert N new logs (seq 41 .. 40+N) at the top
        final newLogs = makeSeries(insertCount, startSeq: 41);
        final combinedAll = <BlockedLog>[...newLogs, ...initial40];
        final shiftedLivePage1 = combinedAll.sublist(0, 20);

        final mergedAfterInsert = tracker.applyLiveSnapshot(shiftedLivePage1);
        expect(mergedAfterInsert.length, 40 + insertCount);
        // Zero duplicates and zero missing boundary items
        final ids = mergedAfterInsert.map((l) => l.id).toSet();
        expect(ids.length, 40 + insertCount);
        expect(
          ids.contains(page1.last.id),
          isTrue,
          reason: 'Old item #20 pushed off live page 1 must not be lost at page boundary',
        );
      });
    }

    test('removes deleted log from live window and never resurfaces deleted older IDs', () {
      final tracker = BlockedLogsPaginationTracker(pageSize: 20);
      final initial40 = makeSeries(40, startSeq: 1);
      final page1 = initial40.sublist(0, 20);
      final page2 = initial40.sublist(20, 40);

      final gen = tracker.generation;
      tracker.applyLiveSnapshot(page1);
      tracker.applyOlderPage(page2, generation: gen);

      // Delete item #5 from live page 1 -> live window refills with item #21 from page 2
      final deletedLiveItem = page1[4];
      final nextLive = <BlockedLog>[
        ...page1.where((l) => l.id != deletedLiveItem.id),
        page2.first,
      ];
      final merged = tracker.applyLiveSnapshot(nextLive);
      expect(merged.any((l) => l.id == deletedLiveItem.id), isFalse);
      expect(merged.length, 39);

      // Explicitly deleted older item cannot be re-added by an overlapping older page
      final deletedOlder = page2[5];
      tracker.markDeletedIds([deletedOlder.id]);
      tracker.applyOlderPage([deletedOlder], generation: gen);
      expect(
        tracker.currentMergedLogs.any((l) => l.id == deletedOlder.id),
        isFalse,
      );
    });

    test('handles identical timestamps deterministically and discards stale fetches after filter/account reset', () {
      final tracker = BlockedLogsPaginationTracker(pageSize: 20);
      final sameTs = DateTime.utc(2026, 12, 28, 12, 0, 0);
      final tied = [
        makeLog(1, sameTs),
        makeLog(3, sameTs),
        makeLog(2, sameTs),
      ];
      final ordered = tracker.applyLiveSnapshot(tied);
      expect(
        ordered.map((l) => l.id).toList(),
        ['log_0003', 'log_0002', 'log_0001'],
      );

      final oldGen = tracker.generation;
      final newGen = tracker.reset();
      expect(newGen, greaterThan(oldGen));
      expect(
        tracker.applyOlderPage([makeLog(99, sameTs)], generation: oldGen),
        isFalse,
      );
      expect(tracker.currentMergedLogs, isEmpty);
    });
  });

  group('P2-02 Shared GlobalConfig session stream', () {
    tearDown(() {
      FirestoreService.instance.setGlobalConfigSourceForTest(null);
    });

    test('3 concurrent screens share 1 upstream subscription and clean up on sign-out/cancel', () async {
      final upstream = StreamController<GlobalConfig>.broadcast();
      var upstreamSubCount = 0;
      var upstreamCancelCount = 0;

      FirestoreService.instance.setGlobalConfigSourceForTest(() {
        upstreamSubCount++;
        final proxy = StreamController<GlobalConfig>();
        final sub = upstream.stream.listen(
          proxy.add,
          onError: proxy.addError,
        );
        proxy.onCancel = () {
          upstreamCancelCount++;
          sub.cancel();
        };
        return proxy.stream;
      });

      final receivedA = <int>[];
      final receivedB = <int>[];
      final receivedC = <int>[];

      final subA = FirestoreService.instance.watchGlobalConfig().listen(
        (c) => receivedA.add(c.maxContinuousMinutes),
      );
      final subB = FirestoreService.instance.watchGlobalConfig().listen(
        (c) => receivedB.add(c.maxContinuousMinutes),
      );

      expect(FirestoreService.instance.activeGlobalConfigListenerCount, 2);
      expect(upstreamSubCount, 1);

      final base = GlobalConfig.defaults();
      upstream.add(base);
      await Future<void>.delayed(Duration.zero);

      // Late 3rd subscriber receives cached value immediately without opening a 2nd upstream listener
      final subC = FirestoreService.instance.watchGlobalConfig().listen(
        (c) => receivedC.add(c.maxContinuousMinutes),
      );
      await Future<void>.delayed(Duration.zero);

      expect(FirestoreService.instance.activeGlobalConfigListenerCount, 3);
      expect(FirestoreService.instance.globalConfigUpstreamSubscribeCount, 1);
      expect(upstreamSubCount, 1);
      expect(receivedA, [base.maxContinuousMinutes]);
      expect(receivedB, [base.maxContinuousMinutes]);
      expect(receivedC, [base.maxContinuousMinutes]);

      // Sign-out / account switch resets stream & clears cache so next account gets zero stale data
      FirestoreService.instance.resetSessionStreams();
      await Future<void>.delayed(Duration.zero);
      expect(FirestoreService.instance.activeGlobalConfigListenerCount, 0);
      expect(FirestoreService.instance.hasActiveGlobalConfigUpstream, isFalse);
      expect(upstreamCancelCount, 1);

      final receivedNextAccount = <int>[];
      final subNext = FirestoreService.instance.watchGlobalConfig().listen(
        (c) => receivedNextAccount.add(c.maxContinuousMinutes),
      );
      await Future<void>.delayed(Duration.zero);
      expect(
        receivedNextAccount,
        isEmpty,
        reason: 'New account must never receive cached GlobalConfig from previous account',
      );

      await subA.cancel();
      await subB.cancel();
      await subC.cancel();
      await subNext.cancel();
      await upstream.close();
      expect(FirestoreService.instance.hasActiveGlobalConfigUpstream, isFalse);
    });
  });
}
