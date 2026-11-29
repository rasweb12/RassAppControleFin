import 'package:flutter/material.dart';
import 'package:intl/intl.dart';
import 'finance_repository.dart';

class CardInvoicePaymentInput {
  const CardInvoicePaymentInput(this.account, this.amount, this.occurredAt);
  final AccountSummary account;
  final num amount;
  final DateTime occurredAt;
}

class CardInvoicePaymentDialog extends StatefulWidget {
  const CardInvoicePaymentDialog({
    required this.invoice,
    required this.accounts,
    super.key,
  });
  final CreditCardInvoiceSummary invoice;
  final List<AccountSummary> accounts;
  @override
  State<CardInvoicePaymentDialog> createState() =>
      _CardInvoicePaymentDialogState();
}

class _CardInvoicePaymentDialogState extends State<CardInvoicePaymentDialog> {
  final _form = GlobalKey<FormState>();
  late final TextEditingController _amount;
  late AccountSummary _account;
  DateTime _day = DateTime.now();
  @override
  void initState() {
    super.initState();
    _amount = TextEditingController(
      text: widget.invoice.openAmount.toStringAsFixed(2),
    );
    _account = widget.accounts.first;
  }

  @override
  void dispose() {
    _amount.dispose();
    super.dispose();
  }

  num? _value(String s) => num.tryParse(
    s.contains(',') ? s.replaceAll('.', '').replaceAll(',', '.') : s,
  );
  @override
  Widget build(BuildContext context) => AlertDialog(
    title: const Text('Pagar fatura'),
    content: SingleChildScrollView(
      child: Form(
        key: _form,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Saldo devido: ${NumberFormat.currency(locale: 'pt_BR', symbol: 'R\$').format(widget.invoice.openAmount)}',
            ),
            const Text(
              'Registro parcial, integral ou antecipado. O limite de compras do cartão não limita este pagamento. Nenhum pagamento é executado no banco.',
            ),
            DropdownButtonFormField<AccountSummary>(
              initialValue: _account,
              isExpanded: true,
              items: widget.accounts
                  .map((a) => DropdownMenuItem(value: a, child: Text(a.name)))
                  .toList(),
              onChanged: (a) {
                if (a != null) setState(() => _account = a);
              },
              decoration: const InputDecoration(
                labelText: 'Conta de pagamento',
              ),
            ),
            Text(
              'Saldo da conta: ${NumberFormat.currency(locale: 'pt_BR', symbol: 'R\$').format(_account.balance)}',
            ),
            TextFormField(
              controller: _amount,
              keyboardType: const TextInputType.numberWithOptions(
                decimal: true,
              ),
              decoration: const InputDecoration(labelText: 'Valor (R\$)'),
              validator: (s) {
                final v = _value(s ?? '');
                return v == null || v <= 0 || v > widget.invoice.openAmount
                    ? 'Informe valor positivo até o saldo devido.'
                    : null;
              },
            ),
            TextButton(
              onPressed: () async {
                final today = DateTime.now();
                final date = await showDatePicker(
                  context: context,
                  initialDate: _day,
                  firstDate: DateTime(2000),
                  lastDate: today,
                );
                if (date != null && mounted) setState(() => _day = date);
              },
              child: Text(
                'Data do pagamento: ${DateFormat('dd/MM/yyyy').format(_day)}',
              ),
            ),
          ],
        ),
      ),
    ),
    actions: [
      TextButton(
        onPressed: () => Navigator.of(context, rootNavigator: true).pop(),
        child: const Text('Cancelar'),
      ),
      FilledButton(
        onPressed: () {
          if (_form.currentState!.validate()) {
            Navigator.of(context, rootNavigator: true).pop(
              CardInvoicePaymentInput(_account, _value(_amount.text)!, _day),
            );
          }
        },
        child: const Text('Pagar'),
      ),
    ],
  );
}
