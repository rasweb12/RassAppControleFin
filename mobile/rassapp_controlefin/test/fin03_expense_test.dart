import 'dart:convert';
import 'dart:io';
import 'package:drift/native.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:rassapp_controlefin/core/network/api_client.dart';
import 'package:rassapp_controlefin/core/security/session_store.dart';
import 'package:rassapp_controlefin/core/storage/offline_database.dart';
import 'package:rassapp_controlefin/core/storage/offline_finance_store.dart';
import 'package:rassapp_controlefin/features/auth/auth_controller.dart';
import 'package:rassapp_controlefin/features/auth/auth_session.dart';
import 'package:rassapp_controlefin/features/finance/finance_repository.dart';
import 'package:rassapp_controlefin/features/synchronization/finance_sync_service.dart';
import 'package:rassapp_controlefin/features/home/finance_forms.dart';

const category = CategorySummary(
  id: 'category',
  name: 'Alimentação',
  flow: 'Expense',
  version: 1,
  archived: false,
);
AccountSummary account(num balance) => AccountSummary(
  id: 'account',
  name: 'Conta de teste',
  currency: 'BRL',
  balance: balance,
  version: 1,
  archived: false,
  overdraftLimit: 200,
);
TransactionSummary expense({
  String status = 'Pending',
  num amount = 50,
  DateTime? day,
}) => TransactionSummary(
  id: 'transaction',
  accountId: 'account',
  categoryId: 'category',
  amount: amount,
  currency: 'BRL',
  flow: 'Expense',
  status: status,
  occurredAt: day ?? DateTime.now(),
  description: 'Sintética',
  version: 1,
);

Future<(FinanceRepository, OfflineFinanceStore)> setup(
  num balance,
  http.Client client,
) async {
  final db = OfflineDatabase(NativeDatabase.memory());
  addTearDown(db.close);
  final store = OfflineFinanceStore.forTesting(db, subject: 'synthetic');
  await store.cacheOne('tenant', 'account', {
    'id': 'account',
    'name': 'Conta de teste',
    'currency': 'BRL',
    'balance': balance,
    'version': 1,
    'isArchived': false,
    'overdraftLimit': 200,
  });
  await store.cacheOne('tenant', 'dashboard', {
    'id': 'BRL',
    'currency': 'BRL',
    'netWorth': balance,
    'income': 0,
    'expense': 0,
    'savingsRate': 0,
    'budgetUsed': 0,
    'activeGoals': 0,
  });
  final auth = AuthController(ApiClient(client: client), MemoryStore());
  await auth.restore();
  return (FinanceRepository(auth, store: Future.value(store)), store);
}

void main() {
  for (final balance in [100, 0, 25, -25]) {
    for (final future in [true, false]) {
      test(
        'expense future=$future balance=$balance preserves realized semantics offline',
        () async {
          final (repo, store) = await setup(
            balance,
            MockClient((_) => throw const SocketException('offline')),
          );
          final day = DateTime.now().add(Duration(days: future ? 5 : -1));
          expect(
            await repo.createTransaction(
              tenantId: 'tenant',
              account: account(balance),
              category: category,
              amount: 50,
              description: 'Sintética',
              occurredAt: day,
            ),
            FinanceWriteState.pending,
          );
          final pending = await store.pending('tenant');
          final cached = (await store.cached('tenant', 'transaction')).single;
          expect(pending, hasLength(1));
          expect(
            pending.single.payload['status'],
            future ? 'Pending' : 'Posted',
          );
          expect(cached['status'], future ? 'Pending' : 'Posted');
          final operationId = pending.single.operationId;
          expect(cached['id'], 'local-$operationId');
          expect(
            (await store.cached('tenant', 'account')).single['balance'],
            future ? balance : balance - 50,
          );
          final dashboard = (await store.cached('tenant', 'dashboard')).single;
          expect(dashboard['netWorth'], future ? balance : balance - 50);
          expect(dashboard['expense'], future ? 0 : 50);
          final utcDay = DateTime.parse(
            pending.single.payload['occurredAt'] as String,
          );
          expect(
            [utcDay.year, utcDay.month, utcDay.day],
            [day.year, day.month, day.day],
          );
        },
      );
    }
  }

  test(
    'online future expense uses Pending even if caller requests Posted',
    () async {
      final (repo, store) = await setup(
        0,
        MockClient((request) async {
          final payload = jsonDecode(request.body) as Map<String, dynamic>;
          expect(payload['status'], 'Pending');
          expect(payload['accountVersion'], 1);
          return http.Response(
            jsonEncode({
              'success': true,
              'data': {'resourceId': 'remote', 'version': 1},
            }),
            200,
          );
        }),
      );
      expect(
        await repo.createTransaction(
          tenantId: 'tenant',
          account: account(0),
          category: category,
          amount: 50,
          description: 'Prevista',
          occurredAt: DateTime.now().add(const Duration(days: 5)),
        ),
        FinanceWriteState.applied,
      );
      expect(await store.pendingCount('tenant'), 0);
      expect(
        (await store.cached('tenant', 'transaction')).single['status'],
        'Pending',
      );
    },
  );

  test('cancel pending expense does not credit realized balance', () async {
    final (repo, store) = await setup(
      0,
      MockClient((_) => throw const SocketException('offline')),
    );
    await repo.cancelTransaction(
      tenantId: 'tenant',
      transaction: expense(),
      account: account(0),
    );
    expect((await store.cached('tenant', 'account')).single['balance'], 0);
    expect((await store.cached('tenant', 'dashboard')).single['expense'], 0);
  });

  for (final change in [
    ('Pending', 'Pending', 0, 0),
    ('Pending', 'Posted', -60, 60),
    ('Posted', 'Pending', 50, -50),
    ('Posted', 'Posted', -10, 10),
  ]) {
    final (before, after, delta, expenseDelta) = change;
    test(
      'editing $before to $after applies only the posted difference',
      () async {
        final (repo, store) = await setup(
          100,
          MockClient((_) => throw const SocketException('offline')),
        );
        await repo.editTransaction(
          tenantId: 'tenant',
          account: account(100),
          transaction: expense(status: before),
          amount: 60,
          description: 'Editada',
          occurredAt: DateTime.now(),
          status: after,
        );
        expect((await store.pending('tenant')).single.payload['status'], after);
        expect(
          (await store.cached('tenant', 'account')).single['version'],
          delta == 0 ? 1 : 2,
        );
        expect(
          (await store.cached('tenant', 'account')).single['balance'],
          100 + delta,
        );
        expect(
          (await store.cached('tenant', 'dashboard')).single['expense'],
          expenseDelta,
        );
      },
    );
  }

  test(
    'labels distinguish forecast pending paid and preserve income semantics',
    () {
      expect(
        expense(day: DateTime.now().add(const Duration(days: 2))).statusLabel,
        'Prevista',
      );
      expect(
        expense(
          day: DateTime.now().subtract(const Duration(days: 2)),
        ).statusLabel,
        'Pendente',
      );
      expect(expense(status: 'Posted').statusLabel, 'Paga');
      expect(
        transactionStatusForDate(
          'Income',
          DateTime.now().add(const Duration(days: 2)),
          'Posted',
        ),
        'Posted',
      );
    },
  );

  test(
    'offline forecast sends its stable operation once after reconnect',
    () async {
      var offline = true;
      var posts = 0;
      String? expectedOperation;
      final (repo, store) = await setup(
        0,
        MockClient((request) async {
          if (offline) throw const SocketException('offline');
          if (request.method == 'POST') {
            posts++;
            final payload = jsonDecode(request.body) as Map<String, dynamic>;
            expect(payload['operationId'], expectedOperation);
            expect(payload['status'], 'Pending');
            return http.Response('{"success":true,"data":{}}', 200);
          }
          return http.Response(
            '{"success":true,"data":{"changes":[],"nextCursor":null}}',
            200,
          );
        }),
      );
      await repo.createTransaction(
        tenantId: 'tenant',
        account: account(0),
        category: category,
        amount: 50,
        description: 'Prevista',
        occurredAt: DateTime.now().add(const Duration(days: 5)),
      );
      expectedOperation = (await store.pending('tenant')).single.operationId;
      offline = false;
      expect(await repo.synchronize('tenant'), FinanceSyncResult.synchronized);
      expect(await repo.synchronize('tenant'), FinanceSyncResult.synchronized);
      expect(posts, 1);
      expect(await store.pendingCount('tenant'), 0);
      expect(await store.cached('tenant', 'transaction'), hasLength(1));
      expect((await store.cached('tenant', 'account')).single['balance'], 0);
    },
  );

  testWidgets(
    'insufficient balance warning is non-blocking with negative BRL projection',
    (tester) async {
      TransactionInput? result;
      await tester.pumpWidget(
        MaterialApp(
          home: Builder(
            builder: (context) => Scaffold(
              body: TextButton(
                onPressed: () async {
                  result = await showTransactionForm(
                    context,
                    flow: 'Expense',
                    accounts: [account(0)],
                    categories: [category],
                    onCreateCategory: (_) async => null,
                  );
                },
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
      await tester.tap(find.byType(DropdownButtonFormField<String>).last);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Alimentação').last);
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextFormField).first, '50');
      tester.testTextInput.hide();
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.byType(SwitchListTile));
      await tester.tap(find.byType(SwitchListTile));
      await tester.pumpAndSettle();
      expect(find.textContaining(r'R$ -50,00'), findsOneWidget);
      expect(find.textContaining('Aviso: saldo insuficiente'), findsOneWidget);
      await tester.tap(find.textContaining('Data da transação:'));
      await tester.pumpAndSettle();
      await tester.tap(find.byTooltip('Next month'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('15').last);
      await tester.tap(find.text('OK'));
      await tester.pumpAndSettle();
      expect(find.text('Despesa prevista'), findsOneWidget);
      expect(
        tester.widget<SwitchListTile>(find.byType(SwitchListTile)).onChanged,
        isNull,
      );
      await tester.ensureVisible(find.text('Registrar'));
      await tester.tap(find.text('Registrar'));
      await tester.pumpAndSettle();
      expect(result, isNotNull);
      expect(result!.status, 'Pending');
      expect(tester.takeException(), isNull);
    },
  );
}

class MemoryStore extends SessionStore {
  @override
  Future<AuthSession?> read() async => AuthSession(
    sessionId: 'synthetic-session',
    accessToken: 'synthetic-access',
    sessionToken: 'synthetic-cookie',
    subject: 'synthetic',
    accessExpiresAt: DateTime.now().toUtc().add(const Duration(hours: 1)),
    sessionExpiresAt: DateTime.now().toUtc().add(const Duration(days: 1)),
  );
  @override
  Future<void> save(AuthSession session) async {}
}
