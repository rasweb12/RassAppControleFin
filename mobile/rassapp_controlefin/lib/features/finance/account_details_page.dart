import 'package:flutter/material.dart';
import '../../core/network/api_client.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/finance_page_scaffold.dart';
import 'finance_repository.dart';
import 'transaction_details_sheet.dart';

class AccountDetailsPage extends StatefulWidget {
  const AccountDetailsPage({
    super.key,
    required this.repository,
    required this.tenantId,
    required this.initialAccount,
    required this.accounts,
    required this.categories,
    required this.onMaintain,
    required this.onIncome,
    required this.onExpense,
    required this.onTransfer,
    required this.onEdit,
    required this.onCancel,
  });
  final FinanceRepository repository;
  final String tenantId;
  final AccountSummary initialAccount;
  final List<AccountSummary> accounts;
  final List<CategorySummary> categories;
  final Future<void> Function(AccountSummary) onMaintain;
  final Future<void> Function() onIncome, onExpense, onTransfer;
  final Future<void> Function(TransactionSummary, AccountSummary) onEdit,
      onCancel;
  @override
  State<AccountDetailsPage> createState() => _AccountDetailsPageState();
}

class _AccountDetailsPageState extends State<AccountDetailsPage> {
  late DateTime _from = DateTime(DateTime.now().year, DateTime.now().month);
  late DateTime _to = DateTime(_from.year, _from.month + 1);
  final _search = TextEditingController();
  AccountStatement? _statement;
  String? _error, _kind;
  bool _loading = false;
  int _page = 1, _request = 0;
  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _request++;
    _search.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    if (widget.initialAccount.id.startsWith('local-')) {
      setState(
        () => _error =
            'Conta pendente de sincronização. O extrato estará disponível após confirmação pela API.',
      );
      return;
    }
    final request = ++_request;
    setState(() {
      _loading = true;
      _error = null;
      _statement = null;
    });
    try {
      final result = await widget.repository.accountStatement(
        tenantId: widget.tenantId,
        accountId: widget.initialAccount.id,
        from: _from,
        to: _to,
        search: _search.text,
        kind: _kind,
        page: _page,
      );
      if (mounted && request == _request) {
        setState(() => _statement = result);
      }
    } on ApiException catch (error) {
      if (mounted && request == _request) {
        setState(
          () => _error = error.failure == ApiFailure.notFound
              ? 'A API não disponibiliza este extrato ou a conta não está acessível. Não foi calculado um extrato substituto.'
              : 'Não foi possível consultar o extrato. Sem rede, somente consultas já salvas ficam disponíveis.',
        );
      }
    } catch (_) {
      if (mounted && request == _request) {
        setState(() => _error = 'Não foi possível carregar o extrato.');
      }
    } finally {
      if (mounted && request == _request) setState(() => _loading = false);
    }
  }

  Future<void> _period() async {
    final picked = await showDateRangePicker(
      context: context,
      firstDate: DateTime(2000),
      lastDate: DateTime(2100),
      initialDateRange: DateTimeRange(
        start: _from,
        end: DateTime(_to.year, _to.month, _to.day - 1),
      ),
    );
    if (picked == null || !mounted) return;
    setState(() {
      _from = DateTime(picked.start.year, picked.start.month, picked.start.day);
      _to = DateTime(picked.end.year, picked.end.month, picked.end.day + 1);
      _page = 1;
    });
    await _load();
  }

  Future<void> _detail(
    TransactionSummary item, {
    String? category,
    String? accountingContext,
  }) async {
    final a = _statement!.account;
    String? name(String? id) {
      for (final account in widget.accounts) {
        if (account.id == id) return account.name;
      }
      return id == a.id ? a.name : null;
    }

    String? categoryName = category;
    for (final value in widget.categories) {
      if (value.id == item.categoryId) categoryName ??= value.name;
    }
    final action = await showTransactionDetails(
      context,
      item,
      canModify: item.accountId == a.id && !a.archived && !_statement!.isCached,
      accountName: name(item.accountId),
      categoryName: categoryName,
      accountingContext: accountingContext,
      sourceName: name(item.sourceAccountId),
      destinationName: name(item.destinationAccountId),
    );
    if (action == TransactionDetailAction.edit) await widget.onEdit(item, a);
    if (action == TransactionDetailAction.cancel) {
      await widget.onCancel(item, a);
    }
    if (mounted && action != null) await _load();
  }

  Future<void> _entry(Map<String, dynamic> row) async {
    if (row['transaction'] != null) {
      await _detail(
        TransactionSummary.fromJson(
          Map<String, dynamic>.from(row['transaction'] as Map),
        ),
        category: row['category'] as String?,
        accountingContext:
            'Registro contábil: ${row['kind']} · ${financialMoney(row['delta'] as num, _statement!.account.currency)} · ${financialDate(DateTime.parse(row['bookedAt'] as String).toLocal())}. Saldo após: ${financialMoney(row['balanceAfter'] as num, _statement!.account.currency)}. Os dados do lançamento abaixo refletem o cadastro atual, não uma cópia histórica.',
      );
      return;
    }
    final account = _statement!.account;
    final booked = DateTime.parse(row['bookedAt'] as String).toLocal();
    await showModalBottomSheet<void>(
      context: context,
      useRootNavigator: true,
      isScrollControlled: true,
      builder: (sheetContext) => SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                'Registro contábil',
                style: Theme.of(sheetContext).textTheme.titleLarge,
              ),
              const SizedBox(height: 16),
              Text(row['description'] as String),
              Text('Conta: ${account.name}'),
              Text('Tipo: ${row['kind']}'),
              Text(
                'Valor: ${financialMoney(row['delta'] as num, account.currency)}',
              ),
              Text(
                'Contabilizado: ${financialDate(booked)} ${booked.hour.toString().padLeft(2, '0')}:${booked.minute.toString().padLeft(2, '0')}',
              ),
              Text(
                row['operationAt'] == null
                    ? 'Data financeira não informada'
                    : 'Data da operação: ${financialDate(DateTime.parse(row['operationAt'] as String).toLocal())}',
              ),
              Text(
                'Saldo após registro: ${financialMoney(row['balanceAfter'] as num, account.currency)}',
              ),
              const Text(
                'Consulta do ledger. Este registro não oferece edição ou exclusão direta.',
              ),
              TextButton(
                onPressed: () => Navigator.pop(sheetContext),
                child: const Text('Fechar'),
              ),
            ],
          ),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = _statement;
    final a = s?.account ?? widget.initialAccount;
    String money(num value) => financialMoney(value, a.currency);
    Widget metric(String label, num value) => Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: LayoutBuilder(
        builder: (context, constraints) {
          final amount = Text(
            money(value),
            style: TextStyle(
              color: value < 0 ? AppTheme.expense : AppTheme.navy,
              fontWeight: FontWeight.w700,
            ),
          );
          if (constraints.maxWidth < 380 ||
              MediaQuery.textScalerOf(context).scale(14) > 20) {
            return Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [Text(label), amount],
            );
          }
          return Row(
            children: [
              Expanded(child: Text(label)),
              const SizedBox(width: 12),
              Flexible(child: amount),
            ],
          );
        },
      ),
    );
    return FinancePageScaffold(
      appBar: AppBar(
        title: Text(a.name),
        actions: [
          PopupMenuButton<String>(
            enabled: s != null && !s.isCached && !_loading,
            tooltip: 'Ações da conta',
            onSelected: (_) async {
              await widget.onMaintain(a);
              if (mounted) await _load();
            },
            itemBuilder: (_) => [
              const PopupMenuItem(
                value: 'maintain',
                child: Text('Editar / arquivar / reativar'),
              ),
            ],
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: _load,
        child: ListView(
          padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
          children: [
            Card(
              child: Padding(
                padding: const EdgeInsets.all(18),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(a.name, style: Theme.of(context).textTheme.titleLarge),
                    Text(
                      '${a.institution ?? 'Instituição não informada'} · ${a.accountType} · ${a.currency}',
                    ),
                    Text(a.archived ? 'Conta arquivada' : 'Conta ativa'),
                    metric(
                      s?.isCached == true
                          ? 'Saldo salvo (não atualizado)'
                          : s == null
                          ? 'Último saldo carregado'
                          : 'Saldo atual da API',
                      a.balance,
                    ),
                  ],
                ),
              ),
            ),
            if (s?.isCached == true)
              Text(
                'Consulta salva em ${s!.cachedAt == null ? 'data não disponível' : financialDate(s.cachedAt!)}. Não inclui alterações posteriores nem lançamentos locais ainda não sincronizados.',
                style: const TextStyle(color: AppTheme.muted),
              ),
            OutlinedButton.icon(
              onPressed: _loading ? null : _period,
              icon: const Icon(Icons.date_range),
              label: Text(
                '${financialDate(_from)} a ${financialDate(DateTime(_to.year, _to.month, _to.day - 1))}',
              ),
            ),
            TextField(
              controller: _search,
              maxLength: 120,
              decoration: InputDecoration(
                labelText: 'Buscar no extrato',
                suffixIcon: IconButton(
                  tooltip: 'Buscar',
                  onPressed: _loading
                      ? null
                      : () {
                          _page = 1;
                          _load();
                        },
                  icon: const Icon(Icons.search),
                ),
              ),
              onSubmitted: (_) {
                _page = 1;
                _load();
              },
            ),
            DropdownButtonFormField<String>(
              initialValue: _kind ?? 'All',
              decoration: const InputDecoration(labelText: 'Tipo'),
              items: const [
                DropdownMenuItem(value: 'Income', child: Text('Receitas')),
                DropdownMenuItem(value: 'Expense', child: Text('Despesas')),
                DropdownMenuItem(value: 'All', child: Text('Todos')),
                DropdownMenuItem(value: 'Opening', child: Text('Abertura')),
                DropdownMenuItem(
                  value: 'Transaction',
                  child: Text('Lançamentos'),
                ),
                DropdownMenuItem(
                  value: 'Transfer',
                  child: Text('Transferências'),
                ),
                DropdownMenuItem(value: 'Adjustment', child: Text('Ajustes')),
                DropdownMenuItem(value: 'Reversal', child: Text('Estornos')),
                DropdownMenuItem(
                  value: 'CardPayment',
                  child: Text('Pagamentos de fatura'),
                ),
                DropdownMenuItem(
                  value: 'Pending',
                  child: Text('Não contabilizados'),
                ),
              ],
              onChanged: _loading
                  ? null
                  : (value) {
                      setState(() {
                        _kind = value == 'All' ? null : value;
                        _page = 1;
                      });
                      _load();
                    },
            ),
            if (_loading)
              const Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: CircularProgressIndicator()),
              ),
            if (_error != null)
              Padding(
                padding: const EdgeInsets.all(16),
                child: Text(
                  _error!,
                  style: const TextStyle(color: AppTheme.expense),
                ),
              ),
            if (s != null) ...[
              if (!s.isReconciled)
                Text(
                  'Divergência: ledger ${money(s.ledgerBalance)} e saldo ${money(a.balance)}. Nenhum ajuste foi realizado.',
                  style: const TextStyle(color: AppTheme.expense),
                ),
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(18),
                  child: Column(
                    children: [
                      const Text(
                        'Totais contábeis de todo o período',
                        style: TextStyle(fontWeight: FontWeight.w800),
                      ),
                      const Text(
                        'Busca e tipo filtram a lista; estes totais e o histórico permanecem relativos ao período completo.',
                      ),
                      metric('Saldo anterior', s.openingBalance),
                      metric(
                        'Aberturas no período',
                        s.totals['openingEntries'] as num,
                      ),
                      metric(
                        'Receitas contabilizadas (líquidas de ajustes)',
                        s.totals['income'] as num,
                      ),
                      metric(
                        'Despesas contabilizadas (líquidas de estornos)',
                        s.totals['expense'] as num,
                      ),
                      metric('Entradas', s.totals['inflows'] as num),
                      metric('Saídas', s.totals['outflows'] as num),
                      metric(
                        'Pagamentos de fatura (já nas saídas)',
                        s.totals['cardPayments'] as num,
                      ),
                      metric('Saldo ao fim do período', s.closingBalance),
                    ],
                  ),
                ),
              ),
              const Text(
                'Extrato · data de contabilização',
                style: TextStyle(fontWeight: FontWeight.w800),
              ),
              Text(
                '${s.total} registros contabilizados no filtro. Valores da página não substituem os totais.',
              ),
              metric(
                'Entradas em todo o filtro',
                s.data['filteredInflows'] as num,
              ),
              metric(
                'Saídas em todo o filtro',
                s.data['filteredOutflows'] as num,
              ),
              for (final row in s.entries)
                Card(
                  child: ListTile(
                    title: Text(row['description'] as String),
                    subtitle: Text(
                      '${row['kind']} · contabilizado ${financialDate(DateTime.parse(row['bookedAt'] as String).toLocal())}\n${row['operationAt'] == null ? 'Data financeira não informada' : 'Operação: ${financialDate(DateTime.parse(row['operationAt'] as String).toLocal())}'}\nSaldo após: ${money(row['balanceAfter'] as num)}',
                    ),
                    trailing: Text(
                      money(row['delta'] as num),
                      style: TextStyle(
                        color: (row['delta'] as num) < 0
                            ? AppTheme.expense
                            : AppTheme.income,
                      ),
                    ),
                    onTap: () => _entry(row),
                  ),
                ),
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  TextButton(
                    onPressed: _loading || _page <= 1
                        ? null
                        : () {
                            _page--;
                            _load();
                          },
                    child: const Text('Anterior'),
                  ),
                  Text('Página $_page'),
                  TextButton(
                    onPressed: _loading || _page * 30 >= s.total
                        ? null
                        : () {
                            _page++;
                            _load();
                          },
                    child: const Text('Próxima'),
                  ),
                ],
              ),
              ExpansionTile(
                title: const Text('Histórico do saldo por contabilização'),
                children: [
                  SizedBox(
                    height: 240,
                    child: ListView.builder(
                      itemCount: s.history.length,
                      itemBuilder: (_, index) {
                        final point = s.history[index];
                        final date = DateTime.parse(
                          point['bookedAt'] as String,
                        ).toLocal();
                        return ListTile(
                          title: Text(
                            '${financialDate(date)} ${date.hour.toString().padLeft(2, '0')}:${date.minute.toString().padLeft(2, '0')}',
                          ),
                          trailing: Text(money(point['balance'] as num)),
                        );
                      },
                    ),
                  ),
                ],
              ),
              const Text(
                'Previstos e pendentes · sem efeito no saldo',
                style: TextStyle(fontWeight: FontWeight.w800),
              ),
              if (s.pending.isEmpty)
                const Text(
                  'Nenhum lançamento não contabilizado retornado neste período/filtro.',
                ),
              for (final row in s.pending)
                Card(
                  child: ListTile(
                    title: Text(row.description),
                    subtitle: Text(
                      '${financialDate(row.occurredAt)} · ${row.statusLabel}',
                    ),
                    trailing: Text(money(row.amount)),
                    onTap: () => _detail(row),
                  ),
                ),
            ],
            if (!a.archived && s != null && !s.isCached)
              Wrap(
                spacing: 8,
                children: [
                  OutlinedButton(
                    onPressed: () async {
                      await widget.onIncome();
                      if (mounted) await _load();
                    },
                    child: const Text('Receita'),
                  ),
                  OutlinedButton(
                    onPressed: () async {
                      await widget.onExpense();
                      if (mounted) await _load();
                    },
                    child: const Text('Despesa'),
                  ),
                  OutlinedButton(
                    onPressed: () async {
                      await widget.onTransfer();
                      if (mounted) await _load();
                    },
                    child: const Text('Transferir'),
                  ),
                ],
              ),
          ],
        ),
      ),
    );
  }
}
