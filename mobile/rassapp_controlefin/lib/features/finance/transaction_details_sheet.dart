import 'package:flutter/material.dart';
import '../../core/theme/app_theme.dart';
import '../home/finance_forms.dart' show showTransactionReversalConfirmation;
import 'finance_repository.dart';

enum TransactionDetailAction { edit, cancel }

String financialMoney(num value, String currency) {
  final parts = value.abs().toStringAsFixed(2).split('.');
  final integer = parts[0].replaceAllMapped(
    RegExp(r'(\d)(?=(\d{3})+(?!\d))'),
    (m) => '${m[1]}.',
  );
  return '${value < 0 ? '-' : ''}${currency == 'BRL' ? 'R\$' : currency} $integer,${parts[1]}';
}

String financialDate(DateTime value) =>
    '${value.day.toString().padLeft(2, '0')}/${value.month.toString().padLeft(2, '0')}/${value.year}';

Future<TransactionDetailAction?> showTransactionDetails(
  BuildContext context,
  TransactionSummary transaction, {
  required bool canModify,
  String? accountName,
  String? categoryName,
  String? sourceName,
  String? destinationName,
  String? accountingContext,
}) => showModalBottomSheet<TransactionDetailAction>(
  context: context,
  useRootNavigator: true,
  isScrollControlled: true,
  builder: (sheetContext) => TransactionDetailsSheet(
    transaction: transaction,
    canModify: canModify,
    accountName: accountName,
    categoryName: categoryName,
    sourceName: sourceName,
    destinationName: destinationName,
    accountingContext: accountingContext,
  ),
);

class TransactionDetailsSheet extends StatelessWidget {
  const TransactionDetailsSheet({
    super.key,
    required this.transaction,
    required this.canModify,
    this.accountName,
    this.categoryName,
    this.sourceName,
    this.destinationName,
    this.accountingContext,
  });
  final TransactionSummary transaction;
  final bool canModify;
  final String? accountName, categoryName, sourceName, destinationName;
  final String? accountingContext;

  @override
  Widget build(BuildContext context) {
    final transfer = transaction.isTransfer;
    final editable =
        canModify &&
        !transfer &&
        !transaction.id.startsWith('local-') &&
        transaction.version > 0 &&
        transaction.status != 'Cancelled';
    final kind = transfer
        ? 'Transferência'
        : transaction.flow == 'Income'
        ? 'Receita'
        : 'Despesa';
    Widget row(String label, String value) => Padding(
      padding: const EdgeInsets.symmetric(vertical: 8),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Expanded(
            child: Text(label, style: const TextStyle(color: AppTheme.muted)),
          ),
          const SizedBox(width: 16),
          Flexible(
            child: Text(
              value,
              textAlign: TextAlign.end,
              style: const TextStyle(fontWeight: FontWeight.w700),
            ),
          ),
        ],
      ),
    );
    return SafeArea(
      child: SizedBox(
        height: MediaQuery.sizeOf(context).height * .8,
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                'Detalhes do lançamento',
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 16),
              if (accountingContext != null)
                Padding(
                  padding: const EdgeInsets.only(bottom: 12),
                  child: Text(
                    accountingContext!,
                    style: const TextStyle(color: AppTheme.muted),
                  ),
                ),
              Text(
                transaction.description.isEmpty
                    ? 'Sem descrição'
                    : transaction.description,
              ),
              row('Tipo', kind),
              row(
                'Valor',
                financialMoney(transaction.amount, transaction.currency),
              ),
              if (transfer) ...[
                row(
                  'Origem',
                  sourceName ?? transaction.sourceAccountId ?? 'Não disponível',
                ),
                row(
                  'Destino',
                  destinationName ??
                      transaction.destinationAccountId ??
                      'Não disponível',
                ),
              ] else ...[
                row('Conta', accountName ?? transaction.accountId),
                row('Categoria', categoryName ?? transaction.categoryId),
              ],
              row('Data da operação', financialDate(transaction.occurredAt)),
              row('Situação', transaction.statusLabel),
              if (transaction.id.startsWith('local-'))
                const Text(
                  'Pendente de sincronização. Ações disponíveis após confirmação pela API.',
                ),
              if (editable) ...[
                const SizedBox(height: 16),
                FilledButton.tonalIcon(
                  onPressed: () => Navigator.of(
                    context,
                    rootNavigator: true,
                  ).pop(TransactionDetailAction.edit),
                  icon: const Icon(Icons.edit_outlined),
                  label: const Text('Editar valor e descrição'),
                ),
                const SizedBox(height: 12),
                OutlinedButton.icon(
                  onPressed: () async {
                    final confirmed = await showTransactionReversalConfirmation(
                      context,
                    );
                    if (confirmed == true && context.mounted) {
                      Navigator.of(
                        context,
                        rootNavigator: true,
                      ).pop(TransactionDetailAction.cancel);
                    }
                  },
                  icon: const Icon(Icons.cancel_outlined),
                  label: const Text('Estornar lançamento'),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}
