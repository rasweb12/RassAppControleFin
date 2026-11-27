import 'dart:io';
import 'package:rassapp_controlefin/core/storage/offline_finance_store.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'package:rassapp_controlefin/features/finance/finance_repository.dart';
import 'package:rassapp_controlefin/features/finance/expense_projection.dart';
import 'package:rassapp_controlefin/features/home/finance_forms.dart';
import 'fin03_expense_test.dart' as fixtures;

TransactionSummary row(
  String id, {
  String flow = 'Expense',
  String status = 'Pending',
  num amount = 20,
  String accountId = 'account',
  String currency = 'BRL',
  DateTime? day,
  String entryType = 'transaction',
}) => TransactionSummary(
  id: id,
  accountId: accountId,
  categoryId: 'category',
  amount: amount,
  currency: currency,
  flow: flow,
  status: status,
  occurredAt: day ?? DateTime(2026, 12, 10),
  description: 'Sintética',
  version: 1,
  entryType: entryType,
);

Future<void> cacheExpense(OfflineFinanceStore store, TransactionSummary item) =>
    store.cacheOne('tenant', 'transaction', {
      'id': item.id,
      'accountId': item.accountId,
      'categoryId': item.categoryId,
      'amount': item.amount,
      'currency': item.currency,
      'flow': item.flow,
      'status': item.status,
      'occurredAt': item.occurredAt.toIso8601String(),
      'description': item.description,
      'version': item.version,
    });
void main() {
  for (final statusArgument in <String?>[null, 'Posted']) {
    test(
      'descriptive edit preserves future paid transaction status=$statusArgument',
      () async {
        final (repo, store) = await fixtures.setup(
          -50,
          MockClient((_) => throw const SocketException('offline')),
        );
        final original = fixtures.expense(
          status: 'Posted',
          day: DateTime.now().add(const Duration(days: 5)),
        );
        await cacheExpense(store, original);
        await repo.editTransaction(
          tenantId: 'tenant',
          account: fixtures.account(-50),
          transaction: original,
          amount: 50,
          description: 'Somente descrição',
          occurredAt: original.occurredAt,
          status: statusArgument,
        );
        final queued = (await store.pending('tenant')).single;
        expect(queued.payload['status'], 'Posted');
        expect(
          (await store.cached('tenant', 'transaction')).single['status'],
          'Posted',
        );
        expect(
          (await store.cached('tenant', 'account')).single['balance'],
          -50,
        );
        expect((await store.cached('tenant', 'account')).single['version'], 1);
        expect(
          (await store.cached('tenant', 'dashboard')).single['expense'],
          0,
        );
      },
    );
  }

  test('only explicit changed date/status changes a paid future expense', () {
    final original = fixtures.expense(
      status: 'Posted',
      day: DateTime.now().add(const Duration(days: 5)),
    );
    expect(
      transactionStatusForEdit(original, original.occurredAt, null),
      'Posted',
    );
    expect(
      transactionStatusForEdit(original, original.occurredAt, 'Pending'),
      'Pending',
    );
    expect(
      transactionStatusForEdit(
        original,
        original.occurredAt.add(const Duration(days: 1)),
        null,
      ),
      'Pending',
    );
    expect(
      transactionStatusForEdit(fixtures.expense(), DateTime.now(), 'Posted'),
      'Posted',
    );
  });

  test(
    'cancelling paid expense restores realized balance exactly once locally',
    () async {
      final (repo, store) = await fixtures.setup(
        -50,
        MockClient((_) => throw const SocketException('offline')),
      );
      await cacheExpense(store, fixtures.expense(status: 'Posted'));
      await repo.cancelTransaction(
        tenantId: 'tenant',
        account: fixtures.account(-50),
        transaction: fixtures.expense(status: 'Posted'),
      );
      expect((await store.cached('tenant', 'account')).single['balance'], 0);
      expect(
        (await store.cached('tenant', 'transaction')).single['status'],
        'Cancelled',
      );
      expect(await store.pendingCount('tenant'), 1);
    },
  );

  test(
    'projection consolidates pending entries inclusive without double counting',
    () {
      final pendingExpense = row('expense', amount: 30);
      final projection = ExpenseProjection.calculate(
        account: fixtures.account(100),
        through: DateTime(2026, 12, 10),
        draftExpense: 50,
        transactions: [
          pendingExpense,
          pendingExpense,
          row('overdue', amount: 20, day: DateTime(2026, 10, 1)),
          row('income', flow: 'Income', amount: 40),
          row('paid', status: 'Posted', amount: 999),
          row('cancelled', status: 'Cancelled', amount: 999),
          row('later', day: DateTime(2026, 12, 11), amount: 999),
          row('another-account', accountId: 'another', amount: 999),
          row('foreign', currency: 'USD', amount: 999),
          row('transfer', entryType: 'Transfer', amount: 999),
        ],
      );
      expect(projection.pendingIncome, 40);
      expect(projection.pendingExpense, 50);
      expect(projection.balance, 40);
    },
  );

  test(
    'projection preserves negative BRL cents and skips newly posted forecasts',
    () {
      final forecast = row('expense', amount: 10.01);
      final account = fixtures.account(-20.02);
      final projection = ExpenseProjection.calculate(
        account: account,
        through: DateTime(2026, 12, 10),
        draftExpense: 0.02,
        transactions: [
          forecast,
          row('income', flow: 'Income', amount: 0.03),
        ],
      );
      expect(projection.balance, -30.02);
      // The newer snapshot has the same identifier and is now realized.
      final realized = ExpenseProjection.calculate(
        account: fixtures.account(-30.03),
        through: DateTime(2026, 12, 10),
        transactions: [
          forecast,
          row('expense', status: 'Posted', amount: 10.01),
        ],
      );
      expect(realized.pendingExpense, 0);
      expect(realized.balance, -30.03);
    },
  );

  testWidgets(
    'form presents consolidated forecast as distinct from available funds',
    (tester) async {
      await tester.pumpWidget(
        MaterialApp(
          home: Builder(
            builder: (context) => Scaffold(
              body: TextButton(
                onPressed: () => showTransactionForm(
                  context,
                  flow: 'Expense',
                  accounts: [fixtures.account(100)],
                  categories: [fixtures.category],
                  transactions: [
                    row('overdue', amount: 140, day: DateTime(2020, 1, 1)),
                    row(
                      'income',
                      flow: 'Income',
                      amount: 10,
                      day: DateTime(2020, 1, 1),
                    ),
                  ],
                  onCreateCategory: (_) async => null,
                ),
                child: const Text('Abrir'),
              ),
            ),
          ),
        ),
      );
      await tester.tap(find.text('Abrir'));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(DropdownButtonFormField<String>).first);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Conta de teste').last);
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextFormField).first, '20');
      tester.testTextInput.hide();
      await tester.pumpAndSettle();
      expect(
        find.textContaining(r'Saldo projetado, não disponível: R$ -50,00'),
        findsOneWidget,
      );
      expect(
        find.textContaining(r'receitas R$ 10,00, despesas R$ 140,00'),
        findsOneWidget,
      );
      expect(find.textContaining('déficit contábil'), findsOneWidget);
      expect(tester.takeException(), isNull);
    },
  );
}
