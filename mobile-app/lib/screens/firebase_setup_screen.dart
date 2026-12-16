import 'dart:convert';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

import '../services/firebase_config_service.dart';
import '../theme/app_theme.dart';
import '../utils/firebase_error_formatter.dart';

/// First-launch setup screen allowing parents to connect any Firebase Spark project
/// via PC QR code pairing, picking `google-services.json`, or pasting JSON.
class FirebaseSetupScreen extends StatefulWidget {
  const FirebaseSetupScreen({super.key, this.allowBack = false});

  /// Whether the screen was opened from Login/Settings with an existing config.
  final bool allowBack;

  @override
  State<FirebaseSetupScreen> createState() => _FirebaseSetupScreenState();
}

class _FirebaseSetupScreenState extends State<FirebaseSetupScreen> {
  final _jsonController = TextEditingController();

  bool _showPasteSection = false;
  bool _isProcessing = false;
  String? _errorMessage;
  SavedFirebaseConfig? _previewConfig;

  @override
  void dispose() {
    _jsonController.dispose();
    super.dispose();
  }

  Future<void> _scanQrFromPc() async {
    if (_isProcessing) {
      return;
    }

    final scannedRaw = await Navigator.of(context).push<String>(
      MaterialPageRoute<String>(
        fullscreenDialog: true,
        builder: (_) => const _QrPairingScannerScreen(),
      ),
    );

    if (!mounted || scannedRaw == null || scannedRaw.trim().isEmpty) {
      return;
    }

    setState(() {
      _isProcessing = true;
      _errorMessage = null;
    });

    try {
      await _validateAndConnect(scannedRaw);
    } on FormatException catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = e.message;
        _previewConfig = null;
      });
    } catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = FirebaseErrorFormatter.format(
          e,
          fallback: 'Không thể ghép nối từ mã QR. Vui lòng thử lại.',
        );
        _previewConfig = null;
      });
    } finally {
      if (mounted) {
        setState(() {
          _isProcessing = false;
        });
      }
    }
  }

  Future<void> _pickGoogleServicesFile() async {
    if (_isProcessing) {
      return;
    }

    setState(() {
      _isProcessing = true;
      _errorMessage = null;
    });

    try {
      final file = await FilePicker.pickFile(type: FileType.any);

      if (file == null) {
        return;
      }

      final bytes = await file.readAsBytes();
      if (bytes.isEmpty) {
        throw const FormatException(
          'Tệp đã chọn trống hoặc không thể đọc nội dung. Hãy thử quét mã QR từ PC hoặc dán nội dung JSON bên dưới.',
        );
      }

      final rawContent = utf8.decode(bytes, allowMalformed: false);

      await _validateAndConnect(rawContent);
    } on FormatException catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = e.message;
        _previewConfig = null;
      });
    } catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = FirebaseErrorFormatter.format(
          e,
          fallback: 'Không thể đọc tệp google-services.json.',
        );
        _previewConfig = null;
      });
    } finally {
      if (mounted) {
        setState(() {
          _isProcessing = false;
        });
      }
    }
  }

  Future<void> _pasteFromClipboard() async {
    final data = await Clipboard.getData(Clipboard.kTextPlain);
    final text = data?.text ?? '';
    if (!mounted) {
      return;
    }
    if (text.trim().isEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Bộ nhớ tạm hiện đang trống.')),
      );
      return;
    }
    setState(() {
      _jsonController.text = text;
      _errorMessage = null;
    });
  }

  Future<void> _submitPastedJson() async {
    if (_isProcessing) {
      return;
    }

    setState(() {
      _isProcessing = true;
      _errorMessage = null;
    });

    try {
      await _validateAndConnect(_jsonController.text);
    } on FormatException catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = e.message;
        _previewConfig = null;
      });
    } catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = FirebaseErrorFormatter.format(
          e,
          fallback: 'Không thể khởi tạo kết nối Firebase.',
        );
        _previewConfig = null;
      });
    } finally {
      if (mounted) {
        setState(() {
          _isProcessing = false;
        });
      }
    }
  }

  Future<void> _validateAndConnect(String rawContent) async {
    final parsed = FirebaseConfigService.parseJsonConfig(rawContent);
    if (mounted) {
      setState(() {
        _previewConfig = parsed;
      });
    }

    final outcome = await FirebaseConfigService.instance.saveAndInitialize(
      parsed,
    );
    if (!mounted) {
      return;
    }

    HapticFeedback.mediumImpact();

    if (outcome.requiresRestart) {
      await showDialog<void>(
        context: context,
        barrierDismissible: false,
        builder: (dialogCtx) => AlertDialog(
          icon: Icon(
            Icons.restart_alt_rounded,
            color: AppColors.of(dialogCtx).accent,
            size: 36,
          ),
          title: const Text('Đã lưu dự án Firebase mới'),
          content: Text(
            'Đã lưu cấu hình cho dự án "${outcome.projectId}".\n\n'
            'Vui lòng đóng hoàn toàn ứng dụng KidGuard Phụ Huynh và mở lại để áp dụng kết nối mới.',
          ),
          actions: [
            FilledButton(
              onPressed: () => SystemNavigator.pop(),
              child: const Text('Đóng ứng dụng ngay'),
            ),
          ],
        ),
      );
      return;
    }

    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          'Đã kết nối dự án Firebase "${outcome.projectId}" thành công!',
        ),
      ),
    );

    if (widget.allowBack && Navigator.of(context).canPop()) {
      Navigator.of(context).pop(true);
    }
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;

    return Scaffold(
      appBar: widget.allowBack
          ? AppBar(title: const Text('Cấu hình Firebase'))
          : null,
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(20),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 460),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  // Gradient Shield Header Card
                  Container(
                    padding: const EdgeInsets.all(22),
                    decoration: BoxDecoration(
                      gradient: const LinearGradient(
                        colors: <Color>[Color(0xFF4F46E5), Color(0xFF2563EB)],
                        begin: Alignment.topLeft,
                        end: Alignment.bottomRight,
                      ),
                      borderRadius: BorderRadius.circular(24),
                      boxShadow: <BoxShadow>[
                        BoxShadow(
                          color: const Color(0xFF4F46E5).withValues(alpha: 0.25),
                          blurRadius: 18,
                          offset: const Offset(0, 8),
                        ),
                      ],
                    ),
                    child: Column(
                      children: [
                        Container(
                          width: 64,
                          height: 64,
                          decoration: BoxDecoration(
                            color: Colors.white.withValues(alpha: 0.18),
                            shape: BoxShape.circle,
                          ),
                          child: const Icon(
                            Icons.qr_code_scanner_rounded,
                            size: 34,
                            color: Colors.white,
                          ),
                        ),
                        const SizedBox(height: 14),
                        Text(
                          'Kết nối dự án Firebase\ncủa gia đình',
                          textAlign: TextAlign.center,
                          style: textTheme.headlineSmall?.copyWith(
                            color: Colors.white,
                            fontWeight: FontWeight.bold,
                            height: 1.25,
                          ),
                        ),
                        const SizedBox(height: 8),
                        Text(
                          'Quét mã QR hiển thị trên KidGuard PC hoặc nạp tệp google-services.json 1 lần duy nhất. '
                          'Ứng dụng tự lưu cấu hình an toàn trên điện thoại của bạn.',
                          textAlign: TextAlign.center,
                          style: textTheme.bodyMedium?.copyWith(
                            color: Colors.white.withValues(alpha: 0.92),
                          ),
                        ),
                        const SizedBox(height: 12),
                        ValueListenableBuilder<String>(
                          valueListenable: FirebaseConfigService
                              .instance
                              .connectionModeNotifier,
                          builder: (context, mode, _) {
                            final isCloud =
                                mode == FirebaseConfigService.modeCloudShared;
                            return Container(
                              padding: const EdgeInsets.symmetric(
                                horizontal: 12,
                                vertical: 6,
                              ),
                              decoration: BoxDecoration(
                                color: Colors.white.withValues(alpha: 0.16),
                                borderRadius: BorderRadius.circular(999),
                                border: Border.all(
                                  color: Colors.white.withValues(alpha: 0.28),
                                ),
                              ),
                              child: Row(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Icon(
                                    isCloud
                                        ? Icons.cloud_queue_rounded
                                        : Icons.verified_user_rounded,
                                    size: 15,
                                    color: Colors.white,
                                  ),
                                  const SizedBox(width: 6),
                                  Flexible(
                                    child: Text(
                                      isCloud
                                          ? 'Chế độ: Cloud dùng chung'
                                          : 'Chế độ: Tự chủ miễn phí (Self-hosted)',
                                      style: textTheme.labelSmall?.copyWith(
                                        color: Colors.white,
                                        fontWeight: FontWeight.w600,
                                      ),
                                      overflow: TextOverflow.ellipsis,
                                    ),
                                  ),
                                ],
                              ),
                            );
                          },
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(height: 16),

                  // Action Card
                  Container(
                    decoration: appColors.cardDecoration(),
                    padding: const EdgeInsets.all(20),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        // Primary: QR Code pairing from PC
                        FilledButton.icon(
                          onPressed: _isProcessing
                              ? null
                              : () {
                                  HapticFeedback.lightImpact();
                                  _scanQrFromPc();
                                },
                          style: FilledButton.styleFrom(
                            minimumSize: const Size.fromHeight(54),
                          ),
                          icon: _isProcessing
                              ? const SizedBox(
                                  width: 20,
                                  height: 20,
                                  child: CircularProgressIndicator(
                                    strokeWidth: 2.2,
                                    color: Colors.white,
                                  ),
                                )
                              : const Icon(Icons.qr_code_scanner_rounded),
                          label: Text(
                            _isProcessing
                                ? 'Đang kiểm tra cấu hình...'
                                : 'Quét mã QR từ máy tính',
                            style: const TextStyle(
                              fontSize: 15,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ),
                        const SizedBox(height: 10),

                        // Secondary: Pick google-services.json file
                        FilledButton.tonalIcon(
                          onPressed: _isProcessing
                              ? null
                              : () {
                                  HapticFeedback.lightImpact();
                                  _pickGoogleServicesFile();
                                },
                          style: FilledButton.styleFrom(
                            minimumSize: const Size.fromHeight(48),
                          ),
                          icon: const Icon(Icons.upload_file_rounded),
                          label: const Text(
                            'Chọn tệp google-services.json',
                            style: TextStyle(
                              fontSize: 14,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ),
                        const SizedBox(height: 10),

                        // Tertiary: Paste JSON
                        OutlinedButton.icon(
                          onPressed: _isProcessing
                              ? null
                              : () {
                                  HapticFeedback.lightImpact();
                                  setState(() {
                                    _showPasteSection = !_showPasteSection;
                                  });
                                },
                          style: OutlinedButton.styleFrom(
                            minimumSize: const Size.fromHeight(46),
                          ),
                          icon: Icon(
                            _showPasteSection
                                ? Icons.expand_less_rounded
                                : Icons.content_paste_rounded,
                          ),
                          label: Text(
                            _showPasteSection
                                ? 'Ẩn ô dán JSON'
                                : 'Dán nội dung JSON',
                          ),
                        ),
                        if (_showPasteSection) ...[
                          const SizedBox(height: 14),
                          TextField(
                            controller: _jsonController,
                            maxLines: 6,
                            minLines: 4,
                            style: textTheme.bodySmall?.copyWith(
                              fontFamily: 'monospace',
                            ),
                            decoration: const InputDecoration(
                              labelText:
                                  'Nội dung google-services.json hoặc mã QR JSON',
                              hintText:
                                  '{\n  "project_info": { ... },\n  "client": [ ... ]\n}',
                              alignLabelWithHint: true,
                            ),
                          ),
                          const SizedBox(height: 10),
                          Row(
                            children: [
                              Expanded(
                                child: TextButton.icon(
                                  onPressed: _isProcessing
                                      ? null
                                      : _pasteFromClipboard,
                                  icon: const Icon(
                                    Icons.content_paste_go_rounded,
                                    size: 18,
                                  ),
                                  label: const Text('Dán từ bộ nhớ'),
                                ),
                              ),
                              const SizedBox(width: 10),
                              Expanded(
                                child: FilledButton.tonalIcon(
                                  onPressed: _isProcessing
                                      ? null
                                      : _submitPastedJson,
                                  icon: const Icon(
                                    Icons.check_circle_rounded,
                                    size: 18,
                                  ),
                                  label: const Text('Lưu & Kết nối'),
                                ),
                              ),
                            ],
                          ),
                        ],
                        if (_previewConfig != null) ...[
                          const SizedBox(height: 14),
                          Container(
                            padding: const EdgeInsets.all(14),
                            decoration: BoxDecoration(
                              color: AppColors.emerald.withValues(alpha: 0.1),
                              borderRadius: BorderRadius.circular(14),
                              border: Border.all(
                                color: AppColors.emerald.withValues(alpha: 0.35),
                              ),
                            ),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Row(
                                  children: [
                                    const Icon(
                                      Icons.verified_rounded,
                                      size: 18,
                                      color: AppColors.emerald,
                                    ),
                                    const SizedBox(width: 6),
                                    Text(
                                      'Đã đọc thông số Firebase',
                                      style: textTheme.titleSmall?.copyWith(
                                        fontWeight: FontWeight.bold,
                                        color: AppColors.emerald,
                                      ),
                                    ),
                                  ],
                                ),
                                const SizedBox(height: 6),
                                Text(
                                  '• Project ID: ${_previewConfig!.projectId}\n'
                                  '• Sender ID: ${_previewConfig!.messagingSenderId}\n'
                                  '• App ID: ${_previewConfig!.appId}\n'
                                  '• API Key: ${_previewConfig!.maskedApiKey}\n'
                                  '• Chế độ: ${_previewConfig!.connectionMode == FirebaseConfigService.modeCloudShared ? 'Cloud dùng chung' : 'Tự chủ miễn phí (Self-hosted)'}',
                                  style: AppTheme.tabular(
                                    textTheme.bodySmall?.copyWith(
                                      color: appColors.primaryText,
                                    ),
                                  ),
                                ),
                              ],
                            ),
                          ),
                        ],
                        if (_errorMessage != null) ...[
                          const SizedBox(height: 14),
                          Container(
                            padding: const EdgeInsets.all(12),
                            decoration: BoxDecoration(
                              color: colorScheme.errorContainer,
                              borderRadius: BorderRadius.circular(14),
                            ),
                            child: Row(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Icon(
                                  Icons.error_outline_rounded,
                                  size: 20,
                                  color: colorScheme.onErrorContainer,
                                ),
                                const SizedBox(width: 8),
                                Expanded(
                                  child: Text(
                                    _errorMessage!,
                                    style: TextStyle(
                                      color: colorScheme.onErrorContainer,
                                      fontWeight: FontWeight.w500,
                                    ),
                                  ),
                                ),
                              ],
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                  const SizedBox(height: 14),

                  // 20-second guide expansion card
                  Container(
                    decoration: appColors.cardDecoration(),
                    child: Theme(
                      data: Theme.of(
                        context,
                      ).copyWith(dividerColor: Colors.transparent),
                      child: ExpansionTile(
                        leading: Icon(
                          Icons.help_outline_rounded,
                          color: appColors.accent,
                        ),
                        title: const Text(
                          'Hướng dẫn ghép nối QR & lấy google-services.json',
                          style: TextStyle(
                            fontWeight: FontWeight.w600,
                            fontSize: 14,
                          ),
                        ),
                        childrenPadding: const EdgeInsets.fromLTRB(
                          18,
                          0,
                          18,
                          16,
                        ),
                        children: [
                          _buildStepRow(
                            context,
                            '1',
                            'Cách nhanh nhất (5 giây): Trên máy tính PC cài KidGuard, mở mục "Ghép nối điện thoại (QR)" rồi bấm nút "Quét mã QR từ máy tính" ở trên.',
                          ),
                          const SizedBox(height: 8),
                          _buildStepRow(
                            context,
                            '2',
                            'Hoặc nạp thủ công: Mở Firebase Console → Project settings (⚙️) → mục Your apps → chọn/thêm ứng dụng Android với package name: com.kidguard.parent.',
                          ),
                          const SizedBox(height: 8),
                          _buildStepRow(
                            context,
                            '3',
                            'Tải tệp google-services.json về điện thoại rồi bấm "Chọn tệp google-services.json". (Lưu ý: KHÔNG nạp tệp firebase-admin.json lên điện thoại).',
                          ),
                        ],
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }

  Widget _buildStepRow(BuildContext context, String step, String text) {
    final appColors = AppColors.of(context);
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Container(
          width: 22,
          height: 22,
          alignment: Alignment.center,
          decoration: BoxDecoration(
            color: appColors.accent.withValues(alpha: 0.14),
            shape: BoxShape.circle,
          ),
          child: Text(
            step,
            style: TextStyle(
              fontSize: 12,
              fontWeight: FontWeight.bold,
              color: appColors.accent,
            ),
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: Text(
            text,
            style: Theme.of(
              context,
            ).textTheme.bodySmall?.copyWith(color: appColors.secondaryText),
          ),
        ),
      ],
    );
  }
}

/// Full-screen QR scanner modal for scanning the KidGuard PC pairing QR code.
class _QrPairingScannerScreen extends StatefulWidget {
  const _QrPairingScannerScreen();

  @override
  State<_QrPairingScannerScreen> createState() =>
      _QrPairingScannerScreenState();
}

class _QrPairingScannerScreenState extends State<_QrPairingScannerScreen> {
  final MobileScannerController _controller = MobileScannerController(
    formats: const <BarcodeFormat>[BarcodeFormat.qrCode],
    detectionSpeed: DetectionSpeed.noDuplicates,
  );

  bool _hasPopped = false;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  void _handleDetect(BarcodeCapture capture) {
    if (_hasPopped) {
      return;
    }
    for (final barcode in capture.barcodes) {
      final raw = barcode.rawValue?.trim();
      if (raw != null && raw.isNotEmpty) {
        _hasPopped = true;
        HapticFeedback.mediumImpact();
        Navigator.of(context).pop(raw);
        return;
      }
    }
  }

  String _errorMessageFor(MobileScannerException error) {
    switch (error.errorCode) {
      case MobileScannerErrorCode.permissionDenied:
        return 'Ứng dụng chưa được cấp quyền Camera. Vui lòng cấp quyền Camera trong Cài đặt Android rồi bấm "Thử lại".';
      case MobileScannerErrorCode.unsupported:
        return 'Thiết bị này không hỗ trợ camera quét mã QR. Bạn có thể chọn tệp google-services.json hoặc dán JSON thủ công.';
      default:
        return 'Không thể mở camera quét mã QR (${error.errorCode.name}). Vui lòng thử lại hoặc nạp tệp google-services.json.';
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: Colors.black,
      appBar: AppBar(
        backgroundColor: Colors.black,
        foregroundColor: Colors.white,
        title: const Text('Quét mã QR từ máy tính'),
        actions: [
          ValueListenableBuilder<MobileScannerState>(
            valueListenable: _controller,
            builder: (context, state, _) {
              if (!state.isInitialized ||
                  state.torchState == TorchState.unavailable) {
                return const SizedBox.shrink();
              }
              final torchOn = state.torchState == TorchState.on;
              return IconButton(
                tooltip: torchOn ? 'Tắt đèn pin' : 'Bật đèn pin',
                onPressed: () {
                  HapticFeedback.lightImpact();
                  _controller.toggleTorch();
                },
                icon: Icon(
                  torchOn
                      ? Icons.flash_on_rounded
                      : Icons.flash_off_rounded,
                  color: torchOn ? Colors.amber : Colors.white,
                ),
              );
            },
          ),
        ],
      ),
      body: Stack(
        fit: StackFit.expand,
        children: [
          MobileScanner(
            controller: _controller,
            onDetect: _handleDetect,
            errorBuilder: (context, error) {
              return Center(
                child: Padding(
                  padding: const EdgeInsets.all(24),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      const Icon(
                        Icons.no_photography_rounded,
                        size: 56,
                        color: Colors.white70,
                      ),
                      const SizedBox(height: 16),
                      Text(
                        _errorMessageFor(error),
                        textAlign: TextAlign.center,
                        style: const TextStyle(
                          color: Colors.white,
                          fontSize: 15,
                          height: 1.4,
                        ),
                      ),
                      const SizedBox(height: 20),
                      Row(
                        mainAxisAlignment: MainAxisAlignment.center,
                        children: [
                          OutlinedButton(
                            style: OutlinedButton.styleFrom(
                              foregroundColor: Colors.white,
                              side: const BorderSide(color: Colors.white54),
                            ),
                            onPressed: () => Navigator.of(context).pop(),
                            child: const Text('Quay lại'),
                          ),
                          const SizedBox(width: 12),
                          FilledButton.icon(
                            onPressed: () => _controller.start(),
                            icon: const Icon(Icons.refresh_rounded, size: 18),
                            label: const Text('Thử lại'),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
              );
            },
          ),
          // Clean scanner viewfinder frame
          IgnorePointer(
            child: Center(
              child: Container(
                width: 250,
                height: 250,
                decoration: BoxDecoration(
                  borderRadius: BorderRadius.circular(24),
                  border: Border.all(
                    color: const Color(0xFF818CF8),
                    width: 3,
                  ),
                ),
              ),
            ),
          ),
          // Bottom guidance pill
          Positioned(
            left: 20,
            right: 20,
            bottom: 32,
            child: SafeArea(
              child: Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: 16,
                  vertical: 14,
                ),
                decoration: BoxDecoration(
                  color: Colors.black.withValues(alpha: 0.72),
                  borderRadius: BorderRadius.circular(16),
                  border: Border.all(
                    color: Colors.white.withValues(alpha: 0.16),
                  ),
                ),
                child: const Text(
                  'Hướng camera vào mã QR trên cửa sổ cài đặt KidGuard PC để tự động điền cấu hình Firebase.',
                  textAlign: TextAlign.center,
                  style: TextStyle(
                    color: Colors.white,
                    fontSize: 13.5,
                    height: 1.35,
                  ),
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
