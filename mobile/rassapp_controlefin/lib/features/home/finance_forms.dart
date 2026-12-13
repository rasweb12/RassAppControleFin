import 'package:flutter/material.dart';

import '../finance/finance_repository.dart';
import '../finance/expense_projection.dart';

enum FinanceAction { account, category, income, expense, transfer }

class AccountInput {
  const AccountInput({
    required this.name,
    required this.openingBalance,
    required this.overdraftLimit,
    required this.accountType,
    this.subtype,
    this.institution,
    required this.includeInNetWorth,
  });
  final String name;
  final num openingBalance;
  final num overdraftLimit;
  final String accountType;
  final String? subtype;
  final String? institution;
  final bool includeInNetWorth;
}

class CategoryInput {
  const CategoryInput({required this.name, required this.flow});
  final String name;
  final String flow;
}

class TransactionInput {
  const TransactionInput({
    required this.account,
    required this.category,
    required this.amount,
    required this.description,
    required this.occurredAt,
    this.status = 'Posted',
  });
  final AccountSummary account;
  final CategorySummary category;
  final num amount;
  final String description;
  final DateTime occurredAt;
  final String status;
}

class TransferInput {
  const TransferInput({
    required this.source,
    required this.destination,
    required this.amount,
    required this.description,
    required this.occurredAt,
  });
  final AccountSummary source;
  final AccountSummary destination;
  final num amount;
  final String description;
  final DateTime occurredAt;
}

class GoalInput {
  const GoalInput({
    required this.name,
    required this.targetAmount,
    this.targetDate,
  });
  final String name;
  final num targetAmount;
  final DateTime? targetDate;
}

Future<FinanceAction?> showFinanceActionSheet(BuildContext context) =>
    showModalBottomSheet<FinanceAction>(
      context: context,
      builder: (context) => SafeArea(
        child: ListView(
          shrinkWrap: true,
          children: [
            const ListTile(title: Text('Novo lançamento')),
            ListTile(
              leading: const Icon(Icons.add_card_outlined),
              title: const Text('Nova conta'),
              onTap: () => Navigator.pop(context, FinanceAction.account),
            ),
            ListTile(
              leading: const Icon(Icons.sell_outlined),
              title: const Text('Nova categoria'),
              onTap: () => Navigator.pop(context, FinanceAction.category),
            ),
            ListTile(
              leading: const Icon(Icons.south_west_outlined),
              title: const Text('Registrar receita'),
              onTap: () => Navigator.pop(context, FinanceAction.income),
            ),
            ListTile(
              leading: const Icon(Icons.north_east_outlined),
              title: const Text('Registrar despesa'),
              onTap: () => Navigator.pop(context, FinanceAction.expense),
            ),
            ListTile(
              leading: const Icon(Icons.swap_horiz_outlined),
              title: const Text('Transferir entre contas'),
              onTap: () => Navigator.pop(context, FinanceAction.transfer),
            ),
          ],
        ),
      ),
    );

Future<AccountInput?> showAccountForm(
  BuildContext context, {
  AccountSummary? initial,
}) => showModalBottomSheet<AccountInput>(
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  builder: (_) => _AccountForm(initial: initial),
);

Future<CategoryInput?> showCategoryForm(
  BuildContext context, {
  String? initialFlow,
  bool lockFlow = false,
}) => showModalBottomSheet<CategoryInput>(
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  builder: (_) =>
      _CategoryForm(initialFlow: initialFlow ?? 'Expense', lockFlow: lockFlow),
);

Future<TransactionInput?> showTransactionForm(
  BuildContext context, {
  required String flow,
  required List<AccountSummary> accounts,
  required List<CategorySummary> categories,
  required Future<CategorySummary?> Function(String flow) onCreateCategory,
  List<TransactionSummary>? transactions,
}) => showModalBottomSheet<TransactionInput>(
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  builder: (_) => _TransactionForm(
    flow: flow,
    accounts: accounts,
    categories: categories,
    transactions: transactions,
    onCreateCategory: onCreateCategory,
  ),
);

Future<GoalInput?> showGoalForm(BuildContext context, {GoalInput? initial}) =>
    showModalBottomSheet<GoalInput>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (_) => _GoalForm(initial: initial),
    );

Future<TransferInput?> showTransferForm(
  BuildContext context,
  List<AccountSummary> accounts,
) => showModalBottomSheet<TransferInput>(
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  builder: (_) => _TransferForm(accounts: accounts),
);

class _AccountForm extends StatefulWidget {
  const _AccountForm({this.initial});
  final AccountSummary? initial;
  @override
  State<_AccountForm> createState() => _AccountFormState();
}

class _AccountFormState extends State<_AccountForm> {
  final _formKey = GlobalKey<FormState>();
  late final TextEditingController _name;
  late final TextEditingController _balance;
  late final TextEditingController _overdraftLimit;
  late final TextEditingController _institution;
  late String _accountType;
  String? _subtype;
  bool _includeInNetWorth = true;

  @override
  void initState() {
    super.initState();
    final account = widget.initial;
    _name = TextEditingController(text: account?.name ?? '');
    _balance = TextEditingController(
      text: account?.balance.toStringAsFixed(2) ?? '0',
    );
    _overdraftLimit = TextEditingController(
      text: account?.overdraftLimit.toStringAsFixed(2) ?? '0',
    );
    _institution = TextEditingController(text: account?.institution ?? '');
    _accountType = account?.accountType ?? 'Bank';
    _subtype = account?.subtype;
    _includeInNetWorth = account?.includeInNetWorth ?? true;
  }

  @override
  void dispose() {
    _name.dispose();
    _balance.dispose();
    _overdraftLimit.dispose();
    _institution.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => _Sheet(
    title: widget.initial == null ? 'Nova conta' : 'Editar conta',
    formKey: _formKey,
    fields: [
      const Text(
        'TIPO DE CONTA',
        style: TextStyle(fontWeight: FontWeight.w800),
      ),
      const SizedBox(height: 8),
      SegmentedButton<String>(
        segments: const [
          ButtonSegment(
            value: 'Bank',
            label: Text('Banco'),
            icon: Icon(Icons.account_balance_outlined),
          ),
          ButtonSegment(
            value: 'Wallet',
            label: Text('Carteira'),
            icon: Icon(Icons.account_balance_wallet_outlined),
          ),
          ButtonSegment(
            value: 'Investment',
            label: Text('Investimento'),
            icon: Icon(Icons.trending_up_outlined),
          ),
        ],
        selected: {_accountType},
        onSelectionChanged: (value) => setState(() {
          _accountType = value.first;
          _subtype = null;
        }),
      ),
      const SizedBox(height: 12),
      TextFormField(
        controller: _name,
        autofocus: true,
        decoration: const InputDecoration(labelText: 'Nome da conta'),
        validator: _required,
      ),
      const SizedBox(height: 12),
      DropdownButtonFormField<String>(
        initialValue: _subtype,
        decoration: const InputDecoration(labelText: 'Subtipo (opcional)'),
        items: _subtypesFor(_accountType)
            .map((value) => DropdownMenuItem(value: value, child: Text(value)))
            .toList(growable: false),
        onChanged: (value) => setState(() => _subtype = value),
      ),
      const SizedBox(height: 12),
      TextFormField(
        controller: _institution,
        textCapitalization: TextCapitalization.words,
        decoration: const InputDecoration(labelText: 'Instituição (opcional)'),
        validator: (value) => value != null && value.trim().length > 120
            ? 'Informe no máximo 120 caracteres.'
            : null,
      ),
      const SizedBox(height: 12),
      TextFormField(
        controller: _overdraftLimit,
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        decoration: const InputDecoration(
          labelText: 'Cheque especial (R\$)',
          helperText: 'Opcional. Permite saldo negativo ate este limite.',
        ),
        validator: (value) {
          final amount = _number(value);
          return amount == null || amount < 0
              ? 'Informe zero ou um limite positivo.'
              : null;
        },
      ),
      SwitchListTile.adaptive(
        contentPadding: EdgeInsets.zero,
        value: _includeInNetWorth,
        onChanged: (value) => setState(() => _includeInNetWorth = value),
        title: const Text('Soma no patrimônio'),
        subtitle: const Text('Considerar este saldo no total geral do app.'),
      ),
      const SizedBox(height: 12),
      TextFormField(
        controller: _balance,
        enabled: widget.initial == null,
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        decoration: const InputDecoration(labelText: 'Saldo inicial (R\$)'),
        validator: (value) {
          final amount = _number(value);
          return amount == null || amount < 0
              ? 'Informe um valor igual ou maior que zero.'
              : null;
        },
      ),
    ],
    submit: 'Salvar conta',
    onSubmit: () {
      if (!_formKey.currentState!.validate()) return;
      Navigator.pop(
        context,
        AccountInput(
          name: _name.text.trim(),
          openingBalance: _number(_balance.text)!,
          overdraftLimit: _number(_overdraftLimit.text)!,
          accountType: _accountType,
          subtype: _subtype,
          institution: _institution.text.trim().isEmpty
              ? null
              : _institution.text.trim(),
          includeInNetWorth: _includeInNetWorth,
        ),
      );
    },
  );
}

List<String> _subtypesFor(String accountType) => switch (accountType) {
  'Bank' => const ['Corrente', 'Poupança', 'Pagamento'],
  'Wallet' => const ['Dinheiro', 'Digital'],
  'Investment' => const ['Reserva', 'Renda fixa', 'Renda variável'],
  _ => const [],
};

class _CategoryForm extends StatefulWidget {
  const _CategoryForm({required this.initialFlow, required this.lockFlow});
  final String initialFlow;
  final bool lockFlow;
  @override
  State<_CategoryForm> createState() => _CategoryFormState();
}

class _CategoryFormState extends State<_CategoryForm> {
  final _formKey = GlobalKey<FormState>();
  final _name = TextEditingController();
  late String _flow = widget.initialFlow;

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => _Sheet(
    title: 'Nova categoria',
    formKey: _formKey,
    fields: [
      TextFormField(
        controller: _name,
        autofocus: true,
        decoration: const InputDecoration(labelText: 'Nome da categoria'),
        validator: _required,
      ),
      const SizedBox(height: 12),
      if (widget.lockFlow)
        TextFormField(
          initialValue: _flow == 'Income' ? 'Receita' : 'Despesa',
          readOnly: true,
          decoration: const InputDecoration(labelText: 'Tipo'),
        )
      else
        DropdownButtonFormField<String>(
          initialValue: _flow,
          decoration: const InputDecoration(labelText: 'Tipo'),
          items: const [
            DropdownMenuItem(value: 'Expense', child: Text('Despesa')),
            DropdownMenuItem(value: 'Income', child: Text('Receita')),
          ],
          onChanged: (value) => setState(() => _flow = value ?? 'Expense'),
        ),
    ],
    submit: 'Salvar categoria',
    onSubmit: () {
      if (!_formKey.currentState!.validate()) return;
      Navigator.pop(
        context,
        CategoryInput(name: _name.text.trim(), flow: _flow),
      );
    },
  );
}

class _TransactionForm extends StatefulWidget {
  const _TransactionForm({
    required this.flow,
    required this.accounts,
    required this.categories,
    required this.onCreateCategory,
    this.transactions,
  });
  final List<TransactionSummary>? transactions;
  final String flow;
  final List<AccountSummary> accounts;
  final List<CategorySummary> categories;
  final Future<CategorySummary?> Function(String flow) onCreateCategory;
  @override
  State<_TransactionForm> createState() => _TransactionFormState();
}

class _TransactionFormState extends State<_TransactionForm> {
  final _formKey = GlobalKey<FormState>();
  final _amount = TextEditingController();
  final _description = TextEditingController();
  String? _accountId;
  String? _categoryId;
  late List<CategorySummary> _categories = List.of(widget.categories);
  bool _creatingCategory = false;
  DateTime _occurredAt = DateTime.now();
  String _status = 'Posted';
  bool get _futureExpense =>
      transactionStatusForDate(widget.flow, _occurredAt, 'Posted') == 'Pending';

  Widget _expenseBalanceNotice() {
    final accounts = widget.accounts.where(
      (account) => account.id == _accountId,
    );
    final amount = _number(_amount.text);
    if (accounts.isEmpty || amount == null || amount <= 0) {
      return const SizedBox.shrink();
    }
    final account = accounts.first;
    final now = DateTime.now();
    final through = _occurredAt.isAfter(now) ? _occurredAt : now;
    final projection = ExpenseProjection.calculate(
      account: account,
      transactions: widget.transactions ?? const [],
      through: through,
      draftExpense: amount,
    );
    String brl(num value) =>
        'R\$ ${value.toStringAsFixed(2).replaceAll('.', ',')}';
    final warning = projection.balance < 0 ? 'Aviso: saldo insuficiente. ' : '';
    final explanation = _status == 'Pending'
        ? 'A despesa prevista ou pendente não altera o saldo realizado.'
        : 'Saldo negativo é déficit contábil, não crédito disponível. Limites para transferências e cartões permanecem.';
    final basis = widget.transactions == null
        ? 'Projeção consolidada indisponível; estimativa apenas deste lançamento.'
        : 'Projeção até ${_dateLabel(through)}, incluindo pendências vencidas: receitas ${brl(projection.pendingIncome)}, despesas ${brl(projection.pendingExpense)}. Base nos lançamentos carregados.';
    return Text(
      '$basis Saldo projetado, não disponível: ${brl(projection.balance)}. $warning$explanation',
    );
  }

  Future<void> _chooseOccurredAt() async {
    final chosen = await showDatePicker(
      context: context,
      initialDate: _occurredAt,
      firstDate: DateTime(2000),
      lastDate: DateTime(DateTime.now().year + 30),
    );
    if (chosen != null && mounted) {
      setState(() {
        _occurredAt = chosen;
        if (_futureExpense) _status = 'Pending';
      });
    }
  }

  @override
  void dispose() {
    _amount.dispose();
    _description.dispose();
    super.dispose();
  }

  Future<void> _createCategory() async {
    if (_creatingCategory) return;
    setState(() => _creatingCategory = true);
    final category = await widget.onCreateCategory(widget.flow);
    if (!mounted) return;
    setState(() {
      _creatingCategory = false;
      if (category != null) {
        _categories = [..._categories, category];
        _categoryId = category.id;
      }
    });
  }

  @override
  Widget build(BuildContext context) => _Sheet(
    title: widget.flow == 'Income' ? 'Registrar receita' : 'Registrar despesa',
    formKey: _formKey,
    fields: [
      DropdownButtonFormField<String>(
        initialValue: _accountId,
        decoration: const InputDecoration(labelText: 'Conta'),
        items: widget.accounts
            .map(
              (item) =>
                  DropdownMenuItem(value: item.id, child: Text(item.name)),
            )
            .toList(),
        onChanged: (value) => setState(() => _accountId = value),
        validator: (value) => value == null ? 'Selecione uma conta.' : null,
      ),
      const SizedBox(height: 12),
      DropdownButtonFormField<String>(
        initialValue: _categoryId,
        decoration: const InputDecoration(labelText: 'Categoria'),
        items: _categories
            .map(
              (item) =>
                  DropdownMenuItem(value: item.id, child: Text(item.name)),
            )
            .toList(),
        onChanged: (value) => setState(() => _categoryId = value),
        validator: (value) => value == null ? 'Selecione uma categoria.' : null,
      ),
      Align(
        alignment: Alignment.centerLeft,
        child: TextButton.icon(
          onPressed: _creatingCategory ? null : _createCategory,
          icon: const Icon(Icons.add),
          label: Text(
            _creatingCategory
                ? 'Criando categoria...'
                : 'Criar categoria de ${widget.flow == 'Income' ? 'receita' : 'despesa'}',
          ),
        ),
      ),
      const SizedBox(height: 12),
      TextFormField(
        controller: _amount,
        onChanged: (_) => setState(() {}),
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        decoration: const InputDecoration(labelText: 'Valor (R\$)'),
        validator: _positive,
      ),
      const SizedBox(height: 12),
      OutlinedButton.icon(
        onPressed: _chooseOccurredAt,
        icon: const Icon(Icons.calendar_today_outlined),
        label: Text('Data da transação: ${_dateLabel(_occurredAt)}'),
      ),
      if (widget.flow == 'Expense') ...[
        SwitchListTile.adaptive(
          contentPadding: EdgeInsets.zero,
          title: Text(_futureExpense ? 'Despesa prevista' : 'Despesa paga'),
          subtitle: Text(
            _futureExpense
                ? 'Data futura: será registrada como prevista.'
                : 'Desative para manter como pendente.',
          ),
          value: _status == 'Posted',
          onChanged: _futureExpense
              ? null
              : (paid) => setState(() => _status = paid ? 'Posted' : 'Pending'),
        ),
        _expenseBalanceNotice(),
      ],
      const SizedBox(height: 12),
      TextFormField(
        controller: _description,
        maxLength: 500,
        decoration: const InputDecoration(labelText: 'Descrição (opcional)'),
      ),
    ],
    submit: 'Registrar',
    onSubmit: () {
      if (!_formKey.currentState!.validate()) return;
      final account = widget.accounts.firstWhere(
        (item) => item.id == _accountId,
      );
      final category = _categories.firstWhere((item) => item.id == _categoryId);
      Navigator.pop(
        context,
        TransactionInput(
          account: account,
          category: category,
          amount: _number(_amount.text)!,
          description: _description.text.trim(),
          occurredAt: _occurredAt,
          status: _status,
        ),
      );
    },
  );
}

class _GoalForm extends StatefulWidget {
  const _GoalForm({this.initial});
  final GoalInput? initial;

  @override
  State<_GoalForm> createState() => _GoalFormState();
}

class _GoalFormState extends State<_GoalForm> {
  final _formKey = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _targetAmount = TextEditingController();
  DateTime? _targetDate;

  @override
  void initState() {
    super.initState();
    final initial = widget.initial;
    if (initial != null) {
      _name.text = initial.name;
      _targetAmount.text = initial.targetAmount.toString();
      _targetDate = initial.targetDate;
    }
  }

  @override
  void dispose() {
    _name.dispose();
    _targetAmount.dispose();
    super.dispose();
  }

  Future<void> _chooseDate() async {
    final today = DateTime.now();
    final chosen = await showDatePicker(
      context: context,
      initialDate: _targetDate ?? today.add(const Duration(days: 30)),
      firstDate: today,
      lastDate: DateTime(today.year + 30),
    );
    if (chosen != null && mounted) setState(() => _targetDate = chosen);
  }

  @override
  Widget build(BuildContext context) => _Sheet(
    title: widget.initial == null ? 'Nova meta' : 'Editar meta',
    formKey: _formKey,
    fields: [
      TextFormField(
        controller: _name,
        autofocus: true,
        decoration: const InputDecoration(labelText: 'Nome da meta'),
        validator: _required,
      ),
      const SizedBox(height: 12),
      TextFormField(
        controller: _targetAmount,
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        decoration: const InputDecoration(labelText: 'Valor da meta (R\$)'),
        validator: _positive,
      ),
      const SizedBox(height: 12),
      OutlinedButton.icon(
        onPressed: _chooseDate,
        icon: const Icon(Icons.event_outlined),
        label: Text(
          _targetDate == null
              ? 'Definir data alvo (opcional)'
              : 'Meta para ${_targetDate!.day.toString().padLeft(2, '0')}/${_targetDate!.month.toString().padLeft(2, '0')}/${_targetDate!.year}',
        ),
      ),
    ],
    submit: widget.initial == null ? 'Salvar meta' : 'Salvar alterações',
    onSubmit: () {
      if (!_formKey.currentState!.validate()) return;
      Navigator.pop(
        context,
        GoalInput(
          name: _name.text.trim(),
          targetAmount: _number(_targetAmount.text)!,
          targetDate: _targetDate,
        ),
      );
    },
  );
}

class _TransferForm extends StatefulWidget {
  const _TransferForm({required this.accounts});
  final List<AccountSummary> accounts;
  @override
  State<_TransferForm> createState() => _TransferFormState();
}

class _TransferFormState extends State<_TransferForm> {
  final _formKey = GlobalKey<FormState>();
  final _amount = TextEditingController();
  final _description = TextEditingController();
  String? _sourceId;
  String? _destinationId;
  DateTime _occurredAt = DateTime.now();

  Future<void> _chooseOccurredAt() async {
    final chosen = await showDatePicker(
      context: context,
      initialDate: _occurredAt,
      firstDate: DateTime(2000),
      lastDate: DateTime(DateTime.now().year + 30),
    );
    if (chosen != null && mounted) setState(() => _occurredAt = chosen);
  }

  @override
  void dispose() {
    _amount.dispose();
    _description.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => _Sheet(
    title: 'Transferir entre contas',
    formKey: _formKey,
    fields: [
      DropdownButtonFormField<String>(
        initialValue: _sourceId,
        decoration: const InputDecoration(labelText: 'Conta de origem'),
        items: widget.accounts
            .map(
              (item) =>
                  DropdownMenuItem(value: item.id, child: Text(item.name)),
            )
            .toList(),
        onChanged: (value) => setState(() => _sourceId = value),
        validator: (value) =>
            value == null ? 'Selecione a conta de origem.' : null,
      ),
      const SizedBox(height: 12),
      DropdownButtonFormField<String>(
        initialValue: _destinationId,
        decoration: const InputDecoration(labelText: 'Conta de destino'),
        items: widget.accounts
            .map(
              (item) =>
                  DropdownMenuItem(value: item.id, child: Text(item.name)),
            )
            .toList(),
        onChanged: (value) => setState(() => _destinationId = value),
        validator: (value) {
          if (value == null) return 'Selecione a conta de destino.';
          return value == _sourceId ? 'Escolha contas diferentes.' : null;
        },
      ),
      const SizedBox(height: 12),
      TextFormField(
        controller: _amount,
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        decoration: const InputDecoration(labelText: 'Valor (R\$)'),
        validator: _positive,
      ),
      const SizedBox(height: 12),
      OutlinedButton.icon(
        onPressed: _chooseOccurredAt,
        icon: const Icon(Icons.calendar_today_outlined),
        label: Text('Data da transferência: ${_dateLabel(_occurredAt)}'),
      ),
      const SizedBox(height: 12),
      TextFormField(
        controller: _description,
        maxLength: 500,
        decoration: const InputDecoration(labelText: 'Descrição (opcional)'),
      ),
    ],
    submit: 'Transferir',
    onSubmit: () {
      if (!_formKey.currentState!.validate()) return;
      final source = widget.accounts.firstWhere((item) => item.id == _sourceId);
      final destination = widget.accounts.firstWhere(
        (item) => item.id == _destinationId,
      );
      if (source.currency != destination.currency) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('As contas devem usar a mesma moeda.')),
        );
        return;
      }
      Navigator.pop(
        context,
        TransferInput(
          source: source,
          destination: destination,
          amount: _number(_amount.text)!,
          description: _description.text.trim(),
          occurredAt: _occurredAt,
        ),
      );
    },
  );
}

class _Sheet extends StatelessWidget {
  const _Sheet({
    required this.title,
    required this.formKey,
    required this.fields,
    required this.submit,
    required this.onSubmit,
  });
  final String title;
  final GlobalKey<FormState> formKey;
  final List<Widget> fields;
  final String submit;
  final VoidCallback onSubmit;
  @override
  Widget build(BuildContext context) => SafeArea(
    top: false,
    child: Padding(
      padding: EdgeInsets.fromLTRB(
        24,
        24,
        24,
        24 + MediaQuery.viewInsetsOf(context).bottom,
      ),
      child: SingleChildScrollView(
        child: Form(
          key: formKey,
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                title,
                style: Theme.of(
                  context,
                ).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w800),
              ),
              const SizedBox(height: 18),
              ...fields,
              const SizedBox(height: 20),
              FilledButton(onPressed: onSubmit, child: Text(submit)),
            ],
          ),
        ),
      ),
    ),
  );
}

String? _required(String? value) =>
    value == null || value.trim().isEmpty ? 'Preencha este campo.' : null;

String _dateLabel(DateTime value) =>
    '${value.day.toString().padLeft(2, '0')}/${value.month.toString().padLeft(2, '0')}/${value.year}';

num? _number(String? value) {
  var normalized = (value ?? '').trim();
  if (normalized.contains(',') && normalized.contains('.')) {
    normalized = normalized.replaceAll('.', '').replaceAll(',', '.');
  } else {
    normalized = normalized.replaceAll(',', '.');
  }
  return num.tryParse(normalized);
}

String? _positive(String? value) =>
    _number(value) == null || _number(value)! <= 0
    ? 'Informe um valor maior que zero.'
    : null;

Future<bool?> showTransactionReversalConfirmation(BuildContext context) =>
    showDialog<bool>(
      context: context,
      useRootNavigator: true,
      builder: (dialog) => AlertDialog(
        title: const Text('Estornar lançamento?'),
        content: const Text(
          'O valor será estornado e o histórico será preservado.',
        ),
        actions: [
          TextButton(
            onPressed: () =>
                Navigator.of(dialog, rootNavigator: true).pop(false),
            child: const Text('Voltar'),
          ),
          FilledButton(
            onPressed: () =>
                Navigator.of(dialog, rootNavigator: true).pop(true),
            child: const Text('Estornar'),
          ),
        ],
      ),
    );
