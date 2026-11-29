import 'package:flutter/material.dart';
import 'package:intl/intl.dart';
import '../../core/network/api_client.dart';
import 'finance_repository.dart';

enum CardCorrectionAction {
  editPurchase,
  cancelPurchase,
  addCharge,
  correctCharge,
}

class CreditCardCorrectionsPage extends StatefulWidget {
  const CreditCardCorrectionsPage({
    required this.repository,
    required this.tenantId,
    required this.card,
    required this.categories,
    super.key,
  });
  final FinanceRepository repository;
  final String tenantId;
  final CreditCardSummary card;
  final List<CategorySummary> categories;
  @override
  State<CreditCardCorrectionsPage> createState() =>
      _CreditCardCorrectionsPageState();
}

class _CreditCardCorrectionsPageState extends State<CreditCardCorrectionsPage> {
  late CreditCardSummary _card;
  List<CreditCardInvoiceSummary> _invoices = [];
  List<CardPurchaseDetail> _purchases = [];
  List<CardAdjustmentDetail> _adjustments = [];
  bool _loading = true;
  String? _error;
  @override
  void initState() {
    super.initState();
    _card = widget.card;
    _load();
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final cards = await widget.repository.creditCards(widget.tenantId);
      final invoices = await widget.repository.invoicesForCorrections(
        widget.tenantId,
        _card.id,
      );
      final purchases = await widget.repository.cardPurchases(
        widget.tenantId,
        _card.id,
      );
      final adjustments = await widget.repository.cardAdjustments(
        widget.tenantId,
        _card.id,
      );
      if (!mounted) return;
      setState(() {
        _card = cards.where((x) => x.id == _card.id).firstOrNull ?? _card;
        _invoices = invoices;
        _purchases = purchases;
        _adjustments = adjustments;
      });
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } catch (_) {
      if (mounted) {
        setState(
          () => _error =
              'Não foi possível carregar as correções. É necessária conexão com a API compatível.',
        );
      }
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _open(
    CardCorrectionAction action, {
    CardPurchaseDetail? purchase,
    CardAdjustmentDetail? charge,
  }) async {
    final changed = await showDialog<bool>(
      context: context,
      useRootNavigator: true,
      builder: (_) => CardCorrectionDialog(
        repository: widget.repository,
        tenantId: widget.tenantId,
        card: _card,
        invoices: _invoices,
        categories: widget.categories,
        action: action,
        purchase: purchase,
        charge: charge,
        adjustments: _adjustments,
      ),
    );
    if (changed == true && mounted) await _load();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Compras e ajustes'),
      actions: [
        IconButton(
          onPressed: _loading ? null : _load,
          tooltip: 'Atualizar histórico',
          icon: const Icon(Icons.refresh),
        ),
      ],
    ),
    body: _loading
        ? const Center(child: CircularProgressIndicator())
        : _error != null
        ? Center(
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Text(_error!),
                  TextButton(
                    onPressed: _load,
                    child: const Text('Tentar novamente'),
                  ),
                ],
              ),
            ),
          )
        : ListView(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 40),
            children: [
              Text(_card.name, style: Theme.of(context).textTheme.titleLarge),
              Text(
                'Limite para compras: ${_cash(_card.limit)} · disponível: ${_cash(_card.availableLimit)}',
              ),
              Text(
                'Principal em aberto: ${_cash(_card.outstanding)} · juros/encargos em aberto: ${_cash(_card.chargesOutstanding)}',
              ),
              const Text(
                'O limite de compras não limita o valor de uma fatura. Pagamentos abatem primeiro o principal e depois os encargos. Não executa pagamento no banco.',
              ),
              const SizedBox(height: 16),
              Text('Faturas', style: Theme.of(context).textTheme.titleMedium),
              for (final invoice in _invoices)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text(
                    '${_month(invoice.competence)} · ${invoice.status}',
                  ),
                  subtitle: Text(
                    'Compras/ajustes: ${_cash(invoice.totalAmount - invoice.chargesAmount)}\nJuros/encargos: ${_cash(invoice.chargesAmount)} · pagos: ${_cash(invoice.paidAmount)}\nRestante: ${_cash(invoice.openAmount)}',
                  ),
                ),
              OutlinedButton.icon(
                onPressed: _card.archived
                    ? null
                    : () => _open(CardCorrectionAction.addCharge),
                icon: const Icon(Icons.receipt_long_outlined),
                label: const Text('Registrar juros ou encargo'),
              ),
              const SizedBox(height: 16),
              Text('Compras', style: Theme.of(context).textTheme.titleMedium),
              if (_purchases.isEmpty) const Text('Nenhuma compra cadastrada.'),
              for (final p in _purchases)
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(12),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          p.description,
                          style: Theme.of(context).textTheme.titleSmall,
                        ),
                        Text(
                          '${_cash(p.amount)} · ${_day(p.purchasedOn)} · ${p.installmentCount} parcela(s)${p.cancelled ? ' · Excluída logicamente' : ''}',
                        ),
                        for (final part in p.installments)
                          Text(
                            'Parcela ${part.number}: ${_cash(part.amount)} · ${_month(part.competence)} · ${part.status}',
                          ),
                        Wrap(
                          spacing: 8,
                          children: [
                            TextButton(
                              onPressed: p.cancelled || _card.archived
                                  ? null
                                  : () => _open(
                                      CardCorrectionAction.editPurchase,
                                      purchase: p,
                                    ),
                              child: const Text('Editar compra'),
                            ),
                            TextButton(
                              onPressed: p.cancelled || _card.archived
                                  ? null
                                  : () => _open(
                                      CardCorrectionAction.cancelPurchase,
                                      purchase: p,
                                    ),
                              child: const Text('Excluir compra'),
                            ),
                          ],
                        ),
                      ],
                    ),
                  ),
                ),
              const SizedBox(height: 16),
              Text(
                'Juros e encargos originais',
                style: Theme.of(context).textTheme.titleMedium,
              ),
              for (final a in _adjustments.where(
                (x) =>
                    (x.kind == 'Interest' || x.kind == 'Fee') &&
                    x.originalAdjustmentId == null,
              ))
                ListTile(
                  title: Text(
                    '${a.kind == 'Interest' ? 'Juros' : 'Encargo'} · ${_cash(a.amount + _adjustments.where((x) => x.originalAdjustmentId == a.id).fold<num>(0, (sum, x) => sum + x.amount))}',
                  ),
                  subtitle: Text(a.reason),
                  trailing: TextButton(
                    onPressed: _card.archived
                        ? null
                        : () => _open(
                            CardCorrectionAction.correctCharge,
                            charge: a,
                          ),
                    child: const Text('Corrigir'),
                  ),
                ),
              const SizedBox(height: 16),
              Text(
                'Histórico de ajustes (preservado)',
                style: Theme.of(context).textTheme.titleMedium,
              ),
              if (_adjustments.isEmpty) const Text('Nenhum ajuste registrado.'),
              for (final a in _adjustments)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text(
                    '${_adjustmentLabel(a.kind)} · ${_cash(a.amount)}',
                  ),
                  subtitle: Text(
                    '${a.reason}\nFatura: ${_month(_invoices.firstWhere((x) => x.id == a.invoiceId).competence)}${a.sourceInvoiceId != null && a.sourceInvoiceId != a.invoiceId ? ' · ajuste de outra fatura' : ''}',
                  ),
                ),
            ],
          ),
  );
}

class CardCorrectionDialog extends StatefulWidget {
  const CardCorrectionDialog({
    required this.repository,
    required this.tenantId,
    required this.card,
    required this.invoices,
    required this.categories,
    required this.action,
    this.purchase,
    this.charge,
    this.adjustments = const [],
    super.key,
  });
  final FinanceRepository repository;
  final String tenantId;
  final CreditCardSummary card;
  final List<CreditCardInvoiceSummary> invoices;
  final List<CategorySummary> categories;
  final CardCorrectionAction action;
  final CardPurchaseDetail? purchase;
  final CardAdjustmentDetail? charge;
  final List<CardAdjustmentDetail> adjustments;
  @override
  State<CardCorrectionDialog> createState() => _CardCorrectionDialogState();
}

class _CardCorrectionDialogState extends State<CardCorrectionDialog> {
  final _form = GlobalKey<FormState>();
  late final TextEditingController _amount, _description, _reason;
  late final String _operationId;
  late DateTime _date;
  String? _categoryId, _invoiceId, _targetId;
  String _kind = 'Interest';
  bool _busy = false, _submitted = false;
  String? _error;
  bool get _purchaseAction =>
      widget.action == CardCorrectionAction.editPurchase ||
      widget.action == CardCorrectionAction.cancelPurchase;
  bool get _cancel => widget.action == CardCorrectionAction.cancelPurchase;
  @override
  void initState() {
    super.initState();
    _operationId = widget.repository.newCardCorrectionOperationId();
    final originalCharge = widget.charge;
    final chargeValue = originalCharge == null
        ? 0
        : originalCharge.amount +
              widget.adjustments
                  .where((x) => x.originalAdjustmentId == originalCharge.id)
                  .fold<num>(0, (a, x) => a + x.amount);
    _amount = TextEditingController(
      text:
          widget.purchase?.amount.toStringAsFixed(2) ??
          (originalCharge == null ? '' : chargeValue.toStringAsFixed(2)),
    );
    _description = TextEditingController(
      text: widget.purchase?.description ?? '',
    );
    _reason = TextEditingController();
    _date = widget.purchase?.purchasedOn ?? DateTime.now();
    _categoryId = widget.purchase?.categoryId;
    _invoiceId =
        originalCharge?.invoiceId ??
        widget.invoices
            .where((x) => x.status != 'Paid' && x.status != 'Cancelled')
            .firstOrNull
            ?.id;
  }

  @override
  void dispose() {
    _amount.dispose();
    _description.dispose();
    _reason.dispose();
    super.dispose();
  }

  CreditCardInvoiceSummary? get _target =>
      widget.invoices.where((x) => x.id == _targetId).firstOrNull;
  String? _required(String? s) =>
      s == null || s.trim().isEmpty ? 'Informe este campo.' : null;
  Future<void> _submit() async {
    if (_busy || !_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _submitted = true;
      _error = null;
    });
    try {
      final repo = widget.repository;
      final p = widget.purchase;
      final reason = _reason.text.trim();
      switch (widget.action) {
        case CardCorrectionAction.editPurchase:
          await repo.reviseCardPurchase(
            tenantId: widget.tenantId,
            operationId: _operationId,
            card: widget.card,
            purchase: p!,
            categoryId: _categoryId!,
            amount: _parse(_amount.text)!,
            description: _description.text.trim(),
            purchasedOn: _date,
            reason: reason,
            adjustmentInvoice: _target,
          );
        case CardCorrectionAction.cancelPurchase:
          await repo.cancelCardPurchase(
            tenantId: widget.tenantId,
            operationId: _operationId,
            card: widget.card,
            purchase: p!,
            reason: reason,
            adjustmentInvoice: _target,
          );
        case CardCorrectionAction.addCharge:
          await repo.addCardCharge(
            tenantId: widget.tenantId,
            operationId: _operationId,
            card: widget.card,
            invoice: widget.invoices.firstWhere((x) => x.id == _invoiceId),
            kind: _kind,
            amount: _parse(_amount.text)!,
            reason: reason,
          );
        case CardCorrectionAction.correctCharge:
          await repo.correctCardCharge(
            tenantId: widget.tenantId,
            operationId: _operationId,
            card: widget.card,
            charge: widget.charge!,
            invoice: widget.invoices.firstWhere((x) => x.id == _invoiceId),
            correctedAmount: _parse(_amount.text)!,
            reason: reason,
            adjustmentInvoice: _target,
          );
      }
      if (mounted) Navigator.of(context, rootNavigator: true).pop(true);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _error = e.message;
          // A rejected validation has no committed receipt; permit correcting fields.
          // Ambiguous transport errors retain the exact operation and frozen payload.
          if (e.statusCode == 400 || e.statusCode == 422) _submitted = false;
        });
      }
    } catch (_) {
      if (mounted) {
        setState(
          () => _error =
              'Não foi possível confirmar o ajuste. Reenvie a mesma operação ou volte e atualize o histórico.',
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final paidHistory = _purchaseAction
        ? widget.purchase!.installments.any(
            (part) =>
                widget.invoices
                    .where((i) => i.id == part.invoiceId)
                    .firstOrNull
                    ?.paidAmount !=
                0,
          )
        : widget.action == CardCorrectionAction.correctCharge &&
              widget.invoices
                      .where((i) => i.id == _invoiceId)
                      .firstOrNull
                      ?.paidAmount !=
                  0;
    final expenseCategories = widget.categories
        .where((x) => !x.archived && x.flow == 'Expense')
        .toList();
    return PopScope(
      canPop: !_busy,
      child: AlertDialog(
        title: Text(switch (widget.action) {
          CardCorrectionAction.editPurchase => 'Editar compra',
          CardCorrectionAction.cancelPurchase => 'Excluir compra?',
          CardCorrectionAction.addCharge => 'Registrar juros ou encargo',
          CardCorrectionAction.correctCharge => 'Corrigir juros ou encargo',
        }),
        content: SingleChildScrollView(
          child: Form(
            key: _form,
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Text(
                  'Correção online, com versão e auditoria. Não executa pagamento nem estorno bancário.',
                ),
                if (_cancel)
                  const Padding(
                    padding: EdgeInsets.symmetric(vertical: 8),
                    child: Text(
                      'A exclusão é lógica. Compras, parcelas e pagamentos históricos permanecem rastreáveis.',
                    ),
                  ),
                if (paidHistory)
                  const Text(
                    'Há histórico pago. Diferenças monetárias devem ir para uma fatura não paga; a fatura original será preservada.',
                  ),
                if (widget.action == CardCorrectionAction.addCharge) ...[
                  DropdownButtonFormField<String>(
                    initialValue: _invoiceId,
                    decoration: const InputDecoration(labelText: 'Fatura'),
                    isExpanded: true,
                    items: widget.invoices
                        .where(
                          (i) => i.status != 'Paid' && i.status != 'Cancelled',
                        )
                        .map(
                          (i) => DropdownMenuItem(
                            value: i.id,
                            child: Text(_month(i.competence)),
                          ),
                        )
                        .toList(),
                    onChanged: _submitted
                        ? null
                        : (v) => setState(() => _invoiceId = v),
                    validator: _required,
                  ),
                  DropdownButtonFormField<String>(
                    initialValue: _kind,
                    decoration: const InputDecoration(labelText: 'Tipo'),
                    items: const [
                      DropdownMenuItem(value: 'Interest', child: Text('Juros')),
                      DropdownMenuItem(value: 'Fee', child: Text('Encargo')),
                    ],
                    onChanged: _submitted
                        ? null
                        : (v) => setState(() => _kind = v!),
                  ),
                ],
                if (widget.action == CardCorrectionAction.editPurchase) ...[
                  TextFormField(
                    controller: _description,
                    enabled: !_submitted,
                    decoration: const InputDecoration(labelText: 'Descrição'),
                    maxLength: 500,
                    validator: _required,
                  ),
                  DropdownButtonFormField<String>(
                    initialValue:
                        expenseCategories.any((c) => c.id == _categoryId)
                        ? _categoryId
                        : null,
                    isExpanded: true,
                    decoration: const InputDecoration(labelText: 'Categoria'),
                    items: expenseCategories
                        .map(
                          (c) => DropdownMenuItem(
                            value: c.id,
                            child: Text(c.name),
                          ),
                        )
                        .toList(),
                    onChanged: _submitted
                        ? null
                        : (v) => setState(() => _categoryId = v),
                    validator: _required,
                  ),
                  TextButton(
                    onPressed: _submitted
                        ? null
                        : () async {
                            final value = await showDatePicker(
                              context: context,
                              initialDate: _date,
                              firstDate: DateTime(2000),
                              lastDate: DateTime(2100),
                            );
                            if (value != null && mounted) {
                              setState(() => _date = value);
                            }
                          },
                    child: Text('Data da compra: ${_day(_date)}'),
                  ),
                  Text(
                    '${widget.purchase!.installmentCount} parcela(s); distribuição de centavos recalculada sem duplicar parcelas.',
                  ),
                ],
                if (!_cancel)
                  TextFormField(
                    controller: _amount,
                    enabled: !_submitted,
                    keyboardType: const TextInputType.numberWithOptions(
                      decimal: true,
                    ),
                    decoration: InputDecoration(
                      labelText:
                          widget.action == CardCorrectionAction.correctCharge
                          ? 'Valor corrigido (zero para remover)'
                          : 'Valor (R\$)',
                    ),
                    validator: (s) {
                      final value = _parse(s ?? '');
                      return value == null ||
                              value < 0 ||
                              (value == 0 &&
                                  widget.action !=
                                      CardCorrectionAction.correctCharge)
                          ? 'Informe um valor válido.'
                          : null;
                    },
                  ),
                if (paidHistory)
                  DropdownButtonFormField<String>(
                    initialValue: _targetId,
                    isExpanded: true,
                    decoration: const InputDecoration(
                      labelText: 'Fatura não paga para ajuste',
                    ),
                    items: widget.invoices
                        .where(
                          (i) =>
                              i.paidAmount == 0 &&
                              i.status != 'Paid' &&
                              i.status != 'Cancelled',
                        )
                        .map(
                          (i) => DropdownMenuItem(
                            value: i.id,
                            child: Text(
                              '${_month(i.competence)} · ${_cash(i.openAmount)}',
                            ),
                          ),
                        )
                        .toList(),
                    onChanged: _submitted
                        ? null
                        : (v) => setState(() => _targetId = v),
                  ),
                TextFormField(
                  controller: _reason,
                  enabled: !_submitted,
                  decoration: const InputDecoration(
                    labelText: 'Motivo da correção',
                  ),
                  maxLength: 500,
                  validator: _required,
                ),
                if (_error != null)
                  Text(
                    _error!,
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.error,
                    ),
                  ),
                if (_submitted && !_busy)
                  const Text(
                    'Para evitar duplicidade, o reenvio mantém os mesmos dados e identificador. Para alterar os dados, volte e atualize o histórico.',
                  ),
              ],
            ),
          ),
        ),
        actions: [
          TextButton(
            onPressed: _busy
                ? null
                : () => Navigator.of(context, rootNavigator: true).pop(false),
            child: const Text('Voltar'),
          ),
          FilledButton(
            onPressed: _busy ? null : _submit,
            child: Text(
              _busy
                  ? 'Confirmando…'
                  : _submitted
                  ? 'Reenviar mesma operação'
                  : _cancel
                  ? 'Confirmar exclusão lógica'
                  : 'Salvar correção',
            ),
          ),
        ],
      ),
    );
  }
}

num? _parse(String text) {
  final v = text.trim();
  final value = num.tryParse(
    v.contains(',') ? v.replaceAll('.', '').replaceAll(',', '.') : v,
  );
  return value != null && value.isFinite ? value : null;
}

String _cash(num value) => NumberFormat.currency(
  locale: 'pt_BR',
  symbol: 'R\$',
  decimalDigits: 2,
).format(value);
String _month(DateTime day) => DateFormat('MM/yyyy').format(day);
String _day(DateTime day) => DateFormat('dd/MM/yyyy').format(day);
String _adjustmentLabel(String kind) => switch (kind) {
  'Interest' => 'Juros',
  'Fee' => 'Encargo',
  'PurchaseEdit' => 'Correção de compra',
  'PurchaseCancel' => 'Exclusão lógica de compra',
  'ChargeCorrection' => 'Correção de encargo',
  _ => 'Ajuste',
};
