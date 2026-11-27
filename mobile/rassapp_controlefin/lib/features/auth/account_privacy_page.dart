import 'package:flutter/material.dart';
import '../../core/network/api_client.dart';
import 'auth_controller.dart';

class AccountPrivacyPage extends StatefulWidget {
  const AccountPrivacyPage({required this.authController, super.key});
  final AuthController authController;
  @override
  State<AccountPrivacyPage> createState() => _AccountPrivacyPageState();
}

class _AccountPrivacyPageState extends State<AccountPrivacyPage> {
  static const _path = '/api/v1/account/deletion-request';
  bool _loading = true;
  bool _confirming = false;
  bool _submitting = false;
  String? _requestId;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  String _readId(Object? data) {
    if (data is! Map ||
        data['status'] != 'Pending' ||
        data['requestId'] is! String ||
        (data['requestId'] as String).isEmpty) {
      throw const ApiException(
        ApiFailure.unexpected,
        'Não foi possível confirmar a solicitação.',
      );
    }
    return data['requestId'] as String;
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final data = await widget.authController.getAuthenticated(_path);
      final id = data == null ? null : _readId(data);
      if (mounted) setState(() => _requestId = id);
    } on ApiException catch (error) {
      if (mounted) setState(() => _error = error.message);
    } catch (_) {
      if (mounted) {
        setState(() => _error = 'Não foi possível consultar sua solicitação.');
      }
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _request() async {
    if (_submitting || _confirming) return;
    setState(() => _confirming = true);
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (_) => const AccountDeletionConfirmationDialog(),
    );
    if (!mounted) return;
    setState(() => _confirming = false);
    if (confirmed != true) return;
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      final data = await widget.authController.postAuthenticated(_path, {
        'confirmation': 'EXCLUIR',
      });
      final id = _readId(data);
      if (mounted) setState(() => _requestId = id);
    } on ApiException catch (error) {
      if (mounted) setState(() => _error = error.message);
    } catch (_) {
      if (mounted) {
        setState(
          () => _error =
              'Não foi possível confirmar o registro. Consulte novamente antes de tentar outra vez.',
        );
      }
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Privacidade e exclusão')),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(24),
        children: [
          const Text(
            'Solicitar exclusão de conta',
            style: TextStyle(fontSize: 22, fontWeight: FontWeight.bold),
          ),
          const SizedBox(height: 16),
          const Text(
            'Você pode registrar um pedido de exclusão da sua conta e dos dados associados. '
            'O registro do pedido não apaga dados nem encerra sua sessão. '
            'A exclusão precisa ser concluída e confirmada separadamente.',
          ),
          const SizedBox(height: 24),
          if (_loading) const Center(child: CircularProgressIndicator()),
          if (_error != null) ...[
            Text(_error!),
            TextButton(
              onPressed: _loading || _submitting ? null : _load,
              child: const Text('Consultar novamente'),
            ),
          ],
          if (_requestId != null) ...[
            const Text(
              'Solicitação pendente',
              style: TextStyle(fontWeight: FontWeight.bold),
            ),
            Text('Protocolo: $_requestId'),
            const Text('Sua conta ainda não foi excluída.'),
          ] else if (!_loading)
            FilledButton(
              onPressed: _error != null || _submitting || _confirming
                  ? null
                  : _request,
              child: Text(
                _submitting ? 'Registrando...' : 'Solicitar exclusão',
              ),
            ),
        ],
      ),
    ),
  );
}

class AccountDeletionConfirmationDialog extends StatefulWidget {
  const AccountDeletionConfirmationDialog({super.key});
  @override
  State<AccountDeletionConfirmationDialog> createState() =>
      _AccountDeletionConfirmationDialogState();
}

class _AccountDeletionConfirmationDialogState
    extends State<AccountDeletionConfirmationDialog> {
  final _confirmation = TextEditingController();
  @override
  void dispose() {
    _confirmation.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
    title: const Text('Confirmar solicitação?'),
    content: SingleChildScrollView(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          const Text(
            'Digite EXCLUIR para registrar o pedido. Nenhum dado será apagado imediatamente.',
          ),
          TextField(
            controller: _confirmation,
            onChanged: (_) => setState(() {}),
            textCapitalization: TextCapitalization.characters,
            decoration: const InputDecoration(labelText: 'Confirmação'),
          ),
        ],
      ),
    ),
    actions: [
      TextButton(
        onPressed: () => Navigator.pop(context, false),
        child: const Text('Cancelar'),
      ),
      FilledButton(
        onPressed: _confirmation.text.trim() == 'EXCLUIR'
            ? () => Navigator.pop(context, true)
            : null,
        child: const Text('Registrar pedido'),
      ),
    ],
  );
}
