import 'dart:convert';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../services/firebase_config_service.dart';
import '../theme/app_theme.dart';

/// First-launch setup screen allowing parents to connect any Firebase Spark project
/// by picking or pasting their own `google-services.json` file.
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
          'Tệp đã chọn trống hoặc không thể đọc nội dung. Hãy thử dán nội dung JSON bên dưới.',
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
        _errorMessage = 'Không thể đọc tệp google-services.json: $e';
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
        _errorMessage = 'Không thể khởi tạo kết nối Firebase: $e';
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
    final parsed = FirebaseConfigService.parseGoogleServicesJson(rawContent);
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
                            Icons.cloud_done_rounded,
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
                          'Chỉ cần nạp tệp google-services.json 1 lần duy nhất. '
                          'Ứng dụng tự trích xuất khóa kết nối và lưu vĩnh viễn trên điện thoại của bạn.',
                          textAlign: TextAlign.center,
                          style: textTheme.bodyMedium?.copyWith(
                            color: Colors.white.withValues(alpha: 0.92),
                          ),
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
                        FilledButton.icon(
                          onPressed: _isProcessing
                              ? null
                              : () {
                                  HapticFeedback.lightImpact();
                                  _pickGoogleServicesFile();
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
                              : const Icon(Icons.upload_file_rounded),
                          label: Text(
                            _isProcessing
                                ? 'Đang kiểm tra tệp...'
                                : 'Chọn tệp google-services.json',
                            style: const TextStyle(
                              fontSize: 15,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ),
                        const SizedBox(height: 10),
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
                                : 'Hoặc dán nội dung JSON',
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
                              labelText: 'Nội dung tệp google-services.json',
                              hintText: '{\n  "project_info": { ... },\n  "client": [ ... ]\n}',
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
                                  '• API Key: ${_previewConfig!.maskedApiKey}',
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
                          'Hướng dẫn lấy google-services.json (20 giây)',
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
                            'Mở Firebase Console trên cùng tài khoản Google đã dùng tạo firebase-admin.json.',
                          ),
                          const SizedBox(height: 8),
                          _buildStepRow(
                            context,
                            '2',
                            'Bấm biểu tượng bánh răng (⚙️) cạnh Project Overview → chọn Project settings.',
                          ),
                          const SizedBox(height: 8),
                          _buildStepRow(
                            context,
                            '3',
                            'Ở tab General, cuộn xuống mục Your apps → bấm biểu tượng Android (Add app).',
                          ),
                          const SizedBox(height: 8),
                          _buildStepRow(
                            context,
                            '4',
                            'Nhập chính xác Android package name là: com.kidguard.parent → bấm Register app.',
                          ),
                          const SizedBox(height: 8),
                          _buildStepRow(
                            context,
                            '5',
                            'Bấm Download google-services.json, lưu vào máy rồi bấm nút xanh ở trên để chọn.',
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
