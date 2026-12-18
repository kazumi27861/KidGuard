import 'package:flutter/foundation.dart';

/// Runs a non-critical [action] (for example the `lastActionSummary` write that
/// accompanies an already-sent command) and never lets it fail the caller.
///
/// Returns `true` when the action succeeded and `false` when it threw.
Future<bool> runBestEffort(
  Future<void> Function() action, {
  required String label,
}) async {
  try {
    await action();
    return true;
  } catch (e) {
    debugPrint('Best-effort "$label" failed (ignored): $e');
    return false;
  }
}
