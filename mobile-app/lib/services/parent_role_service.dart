import 'package:flutter/foundation.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Persists the local parent display role ("Bố", "Mẹ", "Ông", "Bà", or custom;
/// preserves legacy "Phụ huynh" values already saved on upgrade without converting them).
/// Every remote command and device action summary shows who acted.
class ParentRoleService {
  ParentRoleService._();

  static final ParentRoleService instance = ParentRoleService._();

  static const String _prefKey = 'parent_device_role';
  static const String defaultRole = 'Phụ huynh';
  static const List<String> presetRoles = <String>['Bố', 'Mẹ', 'Ông', 'Bà'];

  final ValueNotifier<String> roleNotifier = ValueNotifier<String>(defaultRole);

  String get role => roleNotifier.value;

  Future<void> initialize() async {
    try {
      final prefs = await SharedPreferences.getInstance();
      final saved = prefs.getString(_prefKey)?.trim();
      roleNotifier.value =
          (saved != null && saved.isNotEmpty) ? saved : defaultRole;
    } catch (_) {
      roleNotifier.value = defaultRole;
    }
  }

  Future<void> setRole(String newRole) async {
    final normalized = newRole.trim();
    final effective = normalized.isEmpty ? defaultRole : normalized;
    roleNotifier.value = effective;
    try {
      final prefs = await SharedPreferences.getInstance();
      await prefs.setString(_prefKey, effective);
    } catch (_) {
      // Ignore persistence failures cleanly.
    }
  }
}
