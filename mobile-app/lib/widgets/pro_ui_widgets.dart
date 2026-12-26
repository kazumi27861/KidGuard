import 'package:material_ui/material_ui.dart';

import '../theme/app_theme.dart';

/// Breathing status dot for Online devices and static dot for Offline devices.
class PulsingStatusDot extends StatefulWidget {
  const PulsingStatusDot({
    super.key,
    required this.isOnline,
    this.size = 10,
  });

  final bool isOnline;
  final double size;

  @override
  State<PulsingStatusDot> createState() => _PulsingStatusDotState();
}

class _PulsingStatusDotState extends State<PulsingStatusDot>
    with SingleTickerProviderStateMixin {
  late final AnimationController _controller;

  @override
  void initState() {
    super.initState();
    _controller = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 1600),
    );
    if (widget.isOnline) {
      _controller.repeat(reverse: true);
    }
  }

  @override
  void didUpdateWidget(covariant PulsingStatusDot oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.isOnline && !_controller.isAnimating) {
      _controller.repeat(reverse: true);
    } else if (!widget.isOnline && _controller.isAnimating) {
      _controller.stop();
      _controller.value = 0;
    }
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    if (!widget.isOnline) {
      return Container(
        width: widget.size,
        height: widget.size,
        decoration: BoxDecoration(
          color: Colors.grey.shade500,
          shape: BoxShape.circle,
        ),
      );
    }

    return SizedBox(
      width: widget.size * 2,
      height: widget.size * 2,
      child: Center(
        child: AnimatedBuilder(
          animation: _controller,
          builder: (context, child) {
            final t = Curves.easeInOut.transform(_controller.value);
            final ringSize = widget.size + (widget.size * 0.9 * t);
            return Stack(
              alignment: Alignment.center,
              children: [
                Container(
                  width: ringSize,
                  height: ringSize,
                  decoration: BoxDecoration(
                    color: AppColors.emerald.withValues(alpha: 0.32 * (1 - t)),
                    shape: BoxShape.circle,
                  ),
                ),
                child!,
              ],
            );
          },
          child: Container(
            width: widget.size,
            height: widget.size,
            decoration: const BoxDecoration(
              color: AppColors.emerald,
              shape: BoxShape.circle,
            ),
          ),
        ),
      ),
    );
  }
}

/// Context-aware pastel icon badge reflecting active app category (Video / Game / Browser / Other).
class AppContextBadge extends StatelessWidget {
  const AppContextBadge({
    super.key,
    required this.appName,
    required this.windowTitle,
    this.size = 42,
  });

  final String appName;
  final String windowTitle;
  final double size;

  static const Set<String> _browsers = <String>{
    'chrome',
    'msedge',
    'firefox',
    'brave',
    'coccoc',
    'opera',
  };

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    final lowerApp = appName.trim().toLowerCase();
    final lowerTitle = windowTitle.trim().toLowerCase();

    final IconData icon;
    final Color fg;
    final Color bg;

    if (lowerTitle.contains('youtube') ||
        lowerTitle.contains('netflix') ||
        lowerTitle.contains('tiktok') ||
        lowerTitle.contains('twitch') ||
        lowerApp.contains('vlc') ||
        lowerApp.contains('potplayer')) {
      icon = Icons.play_circle_rounded;
      fg = const Color(0xFFEF4444);
      bg = isDark
          ? const Color(0xFF7F1D1D).withValues(alpha: 0.45)
          : const Color(0xFFFEE2E2);
    } else if (_browsers.contains(lowerApp)) {
      icon = Icons.public_rounded;
      fg = const Color(0xFF2563EB);
      bg = isDark
          ? const Color(0xFF1E3A8A).withValues(alpha: 0.45)
          : const Color(0xFFDBEAFE);
    } else if (lowerApp.isNotEmpty) {
      // Entertainment desktop process matched monitoredGames -> game badge
      icon = Icons.sports_esports_rounded;
      fg = const Color(0xFF7C3AED);
      bg = isDark
          ? const Color(0xFF4C1D95).withValues(alpha: 0.45)
          : const Color(0xFFEDE9FE);
    } else {
      icon = Icons.desktop_windows_rounded;
      fg = isDark ? const Color(0xFF94A3B8) : const Color(0xFF475569);
      bg = isDark ? const Color(0xFF273449) : const Color(0xFFE2E8F0);
    }

    return Container(
      width: size,
      height: size,
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(14),
      ),
      child: Icon(icon, color: fg, size: size * 0.56),
    );
  }
}

/// 10px rounded progress bar with semantic gradient (indigo/blue -> amber >75% -> coral >=100%).
class GradientProgressBar extends StatelessWidget {
  const GradientProgressBar({
    super.key,
    required this.value,
    required this.isOnline,
    this.height = 10,
  });

  final double value;
  final bool isOnline;
  final double height;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final clamped = value.clamp(0.0, 1.0);

    final List<Color> gradientColors;
    if (!isOnline) {
      final muted = appColors.isDark
          ? const Color(0xFF475569)
          : const Color(0xFFCBD5E1);
      gradientColors = <Color>[muted, muted];
    } else if (clamped >= 1.0) {
      gradientColors = const <Color>[Color(0xFFF97316), AppColors.coral];
    } else if (clamped > 0.75) {
      gradientColors = const <Color>[AppColors.amber, Color(0xFFF97316)];
    } else {
      gradientColors = const <Color>[AppColors.lightAccent, Color(0xFF3B82F6)];
    }

    return Container(
      height: height,
      width: double.infinity,
      decoration: BoxDecoration(
        color: appColors.isDark
            ? const Color(0xFF273449)
            : const Color(0xFFE2E8F0),
        borderRadius: BorderRadius.circular(999),
      ),
      child: Align(
        alignment: Alignment.centerLeft,
        child: AnimatedFractionallySizedBox(
          duration: const Duration(milliseconds: 380),
          curve: Curves.easeOutCubic,
          widthFactor: clamped,
          child: Container(
            height: height,
            decoration: BoxDecoration(
              gradient: LinearGradient(colors: gradientColors),
              borderRadius: BorderRadius.circular(999),
            ),
          ),
        ),
      ),
    );
  }
}

class _LightweightPulse extends StatefulWidget {
  const _LightweightPulse({required this.baseColor, required this.child});

  final Color baseColor;
  final Widget child;

  @override
  State<_LightweightPulse> createState() => _LightweightPulseState();
}

class _LightweightPulseState extends State<_LightweightPulse>
    with SingleTickerProviderStateMixin {
  late final AnimationController _controller;

  @override
  void initState() {
    super.initState();
    _controller = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 1100),
    )..repeat(reverse: true);
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return FadeTransition(
      opacity: Tween<double>(begin: 0.45, end: 0.95).animate(
        CurvedAnimation(parent: _controller, curve: Curves.easeInOut),
      ),
      child: IconTheme(
        data: IconThemeData(color: widget.baseColor),
        child: widget.child,
      ),
    );
  }
}

/// Lightweight skeleton matching Tab 1 Hero banner + Device card silhouette.
class DeviceSkeletonList extends StatelessWidget {
  const DeviceSkeletonList({super.key});

  @override
  Widget build(BuildContext context) {
    final colors = AppColors.of(context);
    final baseColor = colors.isDark
        ? const Color(0xFF1E293B)
        : const Color(0xFFE2E8F0);

    return _LightweightPulse(
      baseColor: baseColor,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 12, 16, 100),
        children: [
          Container(
            height: 152,
            decoration: BoxDecoration(
              color: baseColor,
              borderRadius: BorderRadius.circular(24),
            ),
          ),
          const SizedBox(height: 16),
          for (var i = 0; i < 3; i++) ...[
            Container(
              height: 210,
              decoration: BoxDecoration(
                color: baseColor,
                borderRadius: BorderRadius.circular(20),
              ),
            ),
            const SizedBox(height: 12),
          ],
        ],
      ),
    );
  }
}

/// Lightweight skeleton matching blocked log tiles.
class LogSkeletonList extends StatelessWidget {
  const LogSkeletonList({super.key});

  @override
  Widget build(BuildContext context) {
    final colors = AppColors.of(context);
    final baseColor = colors.isDark
        ? const Color(0xFF1E293B)
        : const Color(0xFFE2E8F0);

    return _LightweightPulse(
      baseColor: baseColor,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 12, 16, 100),
        children: [
          Row(
            children: [
              for (var i = 0; i < 4; i++) ...[
                Container(
                  width: 78,
                  height: 34,
                  decoration: BoxDecoration(
                    color: baseColor,
                    borderRadius: BorderRadius.circular(999),
                  ),
                ),
                const SizedBox(width: 8),
              ],
            ],
          ),
          const SizedBox(height: 16),
          for (var i = 0; i < 6; i++) ...[
            Container(
              height: 88,
              decoration: BoxDecoration(
                color: baseColor,
                borderRadius: BorderRadius.circular(20),
              ),
            ),
            const SizedBox(height: 10),
          ],
        ],
      ),
    );
  }
}

/// Lightweight skeleton for RulesScreen loading state.
class RulesSkeletonList extends StatelessWidget {
  const RulesSkeletonList({super.key});

  @override
  Widget build(BuildContext context) {
    final colors = AppColors.of(context);
    final baseColor = colors.isDark
        ? const Color(0xFF1E293B)
        : const Color(0xFFE2E8F0);

    return _LightweightPulse(
      baseColor: baseColor,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 12, 16, 100),
        children: [
          for (var i = 0; i < 4; i++) ...[
            Container(
              height: 112,
              decoration: BoxDecoration(
                color: baseColor,
                borderRadius: BorderRadius.circular(20),
              ),
            ),
            const SizedBox(height: 12),
          ],
        ],
      ),
    );
  }
}
