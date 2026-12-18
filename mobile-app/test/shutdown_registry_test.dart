import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/services/shutdown_registry.dart';
import 'package:kidguard_parent/utils/best_effort.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  group('ShutdownRegistry', () {
    late DateTime now;
    late ShutdownRegistry registry;

    setUp(() {
      SharedPreferences.setMockInitialValues(<String, Object>{});
      now = DateTime(2026, 12, 17, 12, 0, 0);
      registry = ShutdownRegistry(clock: () => now);
    });

    test('set stores deadline per device and notifies listeners', () async {
      var notified = 0;
      registry.addListener(() => notified++);

      await registry.set('pc2', now.add(const Duration(seconds: 60)));

      expect(registry.deadlineFor('pc2'), now.add(const Duration(seconds: 60)));
      expect(registry.deadlineFor('pc3'), isNull);
      expect(registry.isPending('pc2'), isTrue);
      expect(notified, greaterThan(0));
    });

    test('persists and restores across instances (app restart)', () async {
      await registry.set('pc2', now.add(const Duration(seconds: 60)));
      await registry.set('pc3', now.add(const Duration(seconds: 10)));

      final restored = ShutdownRegistry(clock: () => now);
      await restored.load();

      expect(
        restored.deadlineFor('pc2'),
        now.add(const Duration(seconds: 60)),
      );
      expect(
        restored.deadlineFor('pc3'),
        now.add(const Duration(seconds: 10)),
      );
    });

    test('expired deadlines are dropped on load and removed from prefs',
        () async {
      await registry.set('pc2', now.add(const Duration(seconds: 5)));
      await registry.set('pc3', now.add(const Duration(seconds: 60)));

      now = now.add(const Duration(seconds: 30));
      final restored = ShutdownRegistry(clock: () => now);
      await restored.load();

      expect(restored.deadlineFor('pc2'), isNull);
      expect(restored.deadlineFor('pc3'), isNotNull);

      final prefs = await SharedPreferences.getInstance();
      expect(
        prefs.getKeys().where((k) => k.contains('pc2')),
        isEmpty,
      );
    });

    test('deadlineFor never returns an expired deadline; prune removes it',
        () async {
      await registry.set('pc2', now.add(const Duration(seconds: 5)));
      now = now.add(const Duration(seconds: 6));

      expect(registry.deadlineFor('pc2'), isNull);
      expect(registry.isPending('pc2'), isFalse);

      var notified = 0;
      registry.addListener(() => notified++);
      final removed = await registry.pruneExpired();
      expect(removed, 1);
      expect(notified, 1);
      expect(await registry.pruneExpired(), 0);
    });

    test('clear removes only that device, in memory and persisted', () async {
      await registry.set('pc2', now.add(const Duration(seconds: 60)));
      await registry.set('pc3', now.add(const Duration(seconds: 60)));

      await registry.clear('pc2');

      expect(registry.deadlineFor('pc2'), isNull);
      expect(registry.deadlineFor('pc3'), isNotNull);

      final restored = ShutdownRegistry(clock: () => now);
      await restored.load();
      expect(restored.deadlineFor('pc2'), isNull);
      expect(restored.deadlineFor('pc3'), isNotNull);
    });

    test('device ids with odd characters round-trip', () async {
      const id = 'ADMIN-KEM_abc.123';
      await registry.set(id, now.add(const Duration(seconds: 60)));
      final restored = ShutdownRegistry(clock: () => now);
      await restored.load();
      expect(restored.deadlineFor(id), now.add(const Duration(seconds: 60)));
    });

    test('remainingSeconds clamps and handles missing device', () async {
      await registry.set('pc2', now.add(const Duration(seconds: 42)));
      expect(registry.remainingSeconds('pc2'), 42);
      expect(registry.remainingSeconds('nope'), 0);
    });
  });

  group('runBestEffort', () {
    test('returns true when action succeeds', () async {
      var ran = false;
      final ok = await runBestEffort(() async => ran = true, label: 'x');
      expect(ok, isTrue);
      expect(ran, isTrue);
    });

    test('swallows errors (e.g. permission-denied) and returns false',
        () async {
      final ok = await runBestEffort(
        () async => throw StateError('[cloud_firestore/permission-denied]'),
        label: 'lastActionSummary',
      );
      expect(ok, isFalse);
    });

    test('a failing summary does not prevent the caller from continuing',
        () async {
      DateTime? deadline;
      await runBestEffort(
        () async => throw Exception('permission-denied'),
        label: 'summary',
      );
      deadline = DateTime(2026, 12, 17, 12, 1);
      expect(deadline, isNotNull);
    });
  });
}
