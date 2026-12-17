import 'package:google_fonts/google_fonts.dart';
import 'package:material_ui/material_ui.dart';

/// Semantic design tokens supporting both Light Mode and Dark Mode cleanly.
@immutable
class AppColors {
  const AppColors({
    required this.isDark,
    required this.background,
    required this.cardSurface,
    required this.subtleSurface,
    required this.cardBorder,
    required this.primaryText,
    required this.secondaryText,
    required this.accent,
  });

  final bool isDark;
  final Color background;
  final Color cardSurface;
  final Color subtleSurface;
  final Color cardBorder;
  final Color primaryText;
  final Color secondaryText;
  final Color accent;

  static const Color emerald = Color(0xFF10B981);
  static const Color amber = Color(0xFFF59E0B);
  static const Color coral = Color(0xFFEF4444);

  static const Color lightBackground = Color(0xFFF5F7FB);
  static const Color lightSurface = Color(0xFFFFFFFF);
  static const Color lightSubtleSurface = Color(0xFFEEF2F9);
  static const Color lightBorder = Color(0xFFE6ECF5);
  static const Color lightPrimaryText = Color(0xFF0F172A);
  static const Color lightSecondaryText = Color(0xFF64748B);
  static const Color lightAccent = Color(0xFF4338CA);

  static const Color darkBackground = Color(0xFF090F1D);
  static const Color darkSurface = Color(0xFF131C2E);
  static const Color darkSubtleSurface = Color(0xFF1D2940);
  static const Color darkBorder = Color(0xFF26344E);
  static const Color darkPrimaryText = Color(0xFFF8FAFC);
  static const Color darkSecondaryText = Color(0xFF94A3B8);
  static const Color darkAccent = Color(0xFF6366F1);

  static const LinearGradient heroGradient = LinearGradient(
    colors: <Color>[Color(0xFF4338CA), Color(0xFF2563EB), Color(0xFF0284C7)],
    begin: Alignment.topLeft,
    end: Alignment.bottomRight,
  );

  static const AppColors light = AppColors(
    isDark: false,
    background: lightBackground,
    cardSurface: lightSurface,
    subtleSurface: lightSubtleSurface,
    cardBorder: lightBorder,
    primaryText: lightPrimaryText,
    secondaryText: lightSecondaryText,
    accent: lightAccent,
  );

  static const AppColors dark = AppColors(
    isDark: true,
    background: darkBackground,
    cardSurface: darkSurface,
    subtleSurface: darkSubtleSurface,
    cardBorder: darkBorder,
    primaryText: darkPrimaryText,
    secondaryText: darkSecondaryText,
    accent: darkAccent,
  );

  static AppColors of(BuildContext context) {
    return Theme.of(context).brightness == Brightness.dark ? dark : light;
  }

  List<BoxShadow> get cardShadows => isDark
      ? const <BoxShadow>[]
      : <BoxShadow>[
          BoxShadow(
            color: Colors.black.withValues(alpha: 0.045),
            blurRadius: 20,
            offset: const Offset(0, 8),
          ),
          BoxShadow(
            color: Colors.black.withValues(alpha: 0.025),
            blurRadius: 4,
            offset: const Offset(0, 2),
          ),
        ];

  BoxDecoration cardDecoration({
    Color? color,
    Color? borderColor,
    double borderWidth = 1,
    double radius = 20,
    List<BoxShadow>? customShadows,
  }) {
    return BoxDecoration(
      color: color ?? cardSurface,
      borderRadius: BorderRadius.circular(radius),
      border: Border.all(
        color: borderColor ?? cardBorder,
        width: borderWidth,
      ),
      boxShadow: customShadows ?? cardShadows,
    );
  }
}

/// Centralized "UI Pro Max" Material 3 Design System for KidGuard Parent App.
class AppTheme {
  AppTheme._();

  static const List<FontFeature> tabularFeatures = <FontFeature>[
    FontFeature.tabularFigures(),
  ];

  static TextStyle tabular(TextStyle? base) {
    return (base ?? const TextStyle()).copyWith(fontFeatures: tabularFeatures);
  }

  static ThemeData light() {
    const scheme = ColorScheme(
      brightness: Brightness.light,
      primary: AppColors.lightAccent,
      onPrimary: Colors.white,
      primaryContainer: Color(0xFFE0E7FF),
      onPrimaryContainer: Color(0xFF1E1B4B),
      secondary: Color(0xFF2563EB),
      onSecondary: Colors.white,
      secondaryContainer: Color(0xFFDBEAFE),
      onSecondaryContainer: Color(0xFF1E3A8A),
      tertiary: AppColors.emerald,
      onTertiary: Colors.white,
      tertiaryContainer: Color(0xFFD1FAE5),
      onTertiaryContainer: Color(0xFF064E3B),
      error: AppColors.coral,
      onError: Colors.white,
      errorContainer: Color(0xFFFEE2E2),
      onErrorContainer: Color(0xFF7F1D1D),
      surface: AppColors.lightSurface,
      onSurface: AppColors.lightPrimaryText,
      onSurfaceVariant: AppColors.lightSecondaryText,
      surfaceContainerLowest: Colors.white,
      surfaceContainerLow: Color(0xFFF8FAFC),
      surfaceContainer: AppColors.lightSubtleSurface,
      surfaceContainerHigh: Color(0xFFE2E8F0),
      surfaceContainerHighest: Color(0xFFCBD5E1),
      outline: Color(0xFF94A3B8),
      outlineVariant: AppColors.lightBorder,
    );

    return _buildTheme(scheme, AppColors.light, ThemeData.light().textTheme);
  }

  static ThemeData dark() {
    const scheme = ColorScheme(
      brightness: Brightness.dark,
      primary: AppColors.darkAccent,
      onPrimary: Colors.white,
      primaryContainer: Color(0xFF312E81),
      onPrimaryContainer: Color(0xFFE0E7FF),
      secondary: Color(0xFF3B82F6),
      onSecondary: Colors.white,
      secondaryContainer: Color(0xFF1E3A8A),
      onSecondaryContainer: Color(0xFFDBEAFE),
      tertiary: AppColors.emerald,
      onTertiary: Color(0xFF022C22),
      tertiaryContainer: Color(0xFF064E3B),
      onTertiaryContainer: Color(0xFFA7F3D0),
      error: AppColors.coral,
      onError: Colors.white,
      errorContainer: Color(0xFF7F1D1D),
      onErrorContainer: Color(0xFFFECACA),
      surface: AppColors.darkSurface,
      onSurface: AppColors.darkPrimaryText,
      onSurfaceVariant: AppColors.darkSecondaryText,
      surfaceContainerLowest: Color(0xFF0F172A),
      surfaceContainerLow: Color(0xFF172133),
      surfaceContainer: AppColors.darkSubtleSurface,
      surfaceContainerHigh: Color(0xFF334155),
      surfaceContainerHighest: Color(0xFF475569),
      outline: Color(0xFF64748B),
      outlineVariant: AppColors.darkBorder,
    );

    return _buildTheme(scheme, AppColors.dark, ThemeData.dark().textTheme);
  }

  static ThemeData _buildTheme(
    ColorScheme scheme,
    AppColors colors,
    TextTheme baseTextTheme,
  ) {
    final textTheme = GoogleFonts.beVietnamProTextTheme(baseTextTheme).apply(
      bodyColor: colors.primaryText,
      displayColor: colors.primaryText,
    );

    return ThemeData(
      useMaterial3: true,
      brightness: scheme.brightness,
      colorScheme: scheme,
      scaffoldBackgroundColor: colors.background,
      textTheme: textTheme,
      appBarTheme: AppBarTheme(
        backgroundColor: colors.background,
        foregroundColor: colors.primaryText,
        elevation: 0,
        scrolledUnderElevation: 0,
        centerTitle: false,
        titleTextStyle: textTheme.titleLarge?.copyWith(
          fontWeight: FontWeight.bold,
          color: colors.primaryText,
        ),
      ),
      cardTheme: CardThemeData(
        color: colors.cardSurface,
        elevation: 0,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(20),
          side: BorderSide(color: colors.cardBorder, width: 1),
        ),
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: colors.subtleSurface.withValues(alpha: 0.6),
        contentPadding: const EdgeInsets.symmetric(
          horizontal: 16,
          vertical: 14,
        ),
        border: OutlineInputBorder(
          borderRadius: BorderRadius.circular(14),
          borderSide: BorderSide(color: colors.cardBorder),
        ),
        enabledBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(14),
          borderSide: BorderSide(color: colors.cardBorder),
        ),
        focusedBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(14),
          borderSide: BorderSide(color: colors.accent, width: 1.8),
        ),
      ),
      chipTheme: ChipThemeData(
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(999)),
        side: BorderSide(color: colors.cardBorder),
      ),
      bottomSheetTheme: BottomSheetThemeData(
        backgroundColor: colors.cardSurface,
        surfaceTintColor: Colors.transparent,
        showDragHandle: true,
        shape: const RoundedRectangleBorder(
          borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
        ),
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: colors.cardSurface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(24)),
      ),
      snackBarTheme: SnackBarThemeData(
        behavior: SnackBarBehavior.floating,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(14),
          ),
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(14),
          ),
        ),
      ),
      dividerColor: colors.cardBorder,
    );
  }
}
