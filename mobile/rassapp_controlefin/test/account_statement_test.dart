import 'dart:convert';
import 'dart:io';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:rassapp_controlefin/core/network/api_client.dart';
import 'package:rassapp_controlefin/features/finance/finance_repository.dart';
import 'package:rassapp_controlefin/features/finance/account_details_page.dart';
import 'package:rassapp_controlefin/features/finance/transaction_details_sheet.dart';
import 'fin03_expense_test.dart' as fixtures;

Map<String, dynamic> statement({String id = 'account', num balance = 90}) => {
  'account': {
    'id': id,
    'name': 'Conta sintética',
    'currency': 'BRL',
    'balance': balance,
    'version': 2,
    'isArchived': false,
    'accountType': 'Bank',
    'institution': 'Instituição sintética',
  },
  'from': '2026-11-01T00:00:00Z',
  'to': '2026-12-01T00:00:00Z',
  'openingBalance': 100,
  'closingBalance': 90,
  'ledgerBalance': 90,
  'isReconciled': true,
  'totals': {
    'income': 0,
    'expense': 10,
    'inflows': 0,
    'outflows': 10,
    'openingEntries': 0,
    'cardPayments': 0,
  },
  'filteredInflows': 0,
  'filteredOutflows': 10,
  'entries': {
    'items': [
      {
        'id': 'ledger1',
        'resourceId': 'tx1',
        'kind': 'Transaction',
        'delta': -10,
        'bookedAt': '2026-11-02T12:00:00Z',
        'operationAt': '2026-10-31T12:00:00Z',
        'description': 'Despesa sintética',
        'category': 'Alimentação',
        'balanceAfter': 90,
        'transaction': {
          'id': 'tx1',
          'accountId': 'account',
          'categoryId': 'category',
          'amount': 10,
          'currency': 'BRL',
          'flow': 'Expense',
          'status': 'Posted',
          'occurredAt': '2026-10-31T12:00:00Z',
          'description': 'Despesa sintética',
          'version': 1,
        },
      },
    ],
    'total': 100,
    'pageNumber': 1,
    'pageSize': 30,
  },
  'history': [
    {'bookedAt': '2026-11-02T12:00:00Z', 'balance': 90},
  ],
  'pending': [],
};
http.Response envelope(Map<String, dynamic> data) => http.Response(
  jsonEncode({'success': true, 'data': data}),
  200,
  headers: {'content-type': 'application/json'},
);

void main() {
  test(
    'statement retains whole-period totals, booking and operation dates, and query scope',
    () async {
      late Uri seen;
      final (repo, _) = await fixtures.setup(
        90,
        MockClient((request) async {
          seen = request.url;
          return envelope(statement());
        }),
      );
      final result = await repo.accountStatement(
        tenantId: 'tenant',
        accountId: 'account',
        from: DateTime.utc(2026, 11),
        to: DateTime.utc(2026, 12),
        kind: 'Transfer',
        search: 'texto',
        page: 2,
      );
      expect(seen.path, '/api/v1/accounts/account/statement');
      expect(seen.queryParameters['page'], '2');
      expect(seen.queryParameters['kind'], 'Transfer');
      expect(seen.queryParameters['from'], '2026-11-01T00:00:00.000Z');
      expect(result.total, 100);
      expect(result.totals['expense'], 10);
      expect(
        result.entries[0]['bookedAt'],
        isNot(result.entries[0]['operationAt']),
      );
      expect(result.isCached, isFalse);
    },
  );
  test(
    'offline reads only exact cached account, period, filter and tenant',
    () async {
      var offline = false;
      final (repo, _) = await fixtures.setup(
        90,
        MockClient((_) async {
          if (offline) throw const SocketException('Synthetic');
          return envelope(statement());
        }),
      );
      Future<AccountStatement> read({
        String tenant = 'tenant',
        String account = 'account',
        String search = '',
      }) => repo.accountStatement(
        tenantId: tenant,
        accountId: account,
        from: DateTime.utc(2026, 11),
        to: DateTime.utc(2026, 12),
        search: search,
      );
      await read();
      offline = true;
      final cached = await read();
      expect(cached.isCached, isTrue);
      expect(cached.account.balance, 90);
      expect(cached.cachedAt, isNotNull);
      await expectLater(
        read(tenant: 'other-tenant'),
        throwsA(isA<ApiException>()),
      );
      await expectLater(
        read(account: 'other-account'),
        throwsA(isA<ApiException>()),
      );
      await expectLater(
        read(search: 'different'),
        throwsA(isA<ApiException>()),
      );
    },
  );
  test('403 never falls back to a previously cached statement', () async {
    var forbidden = false;
    final (repo, _) = await fixtures.setup(
      90,
      MockClient(
        (_) async => forbidden
            ? http.Response(
                jsonEncode({
                  'success': false,
                  'error': {'code': 'FORBIDDEN', 'message': 'Synthetic'},
                }),
                403,
                headers: {'content-type': 'application/json'},
              )
            : envelope(statement()),
      ),
    );
    Future<AccountStatement> read() => repo.accountStatement(
      tenantId: 'tenant',
      accountId: 'account',
      from: DateTime.utc(2026, 11),
      to: DateTime.utc(2026, 12),
    );
    await read();
    forbidden = true;
    await expectLater(
      read(),
      throwsA(
        isA<ApiException>().having(
          (e) => e.failure,
          'failure',
          ApiFailure.forbidden,
        ),
      ),
    );
  });
  test('response for another account is not accepted or cached', () async {
    final (repo, store) = await fixtures.setup(
      90,
      MockClient((_) async => envelope(statement(id: 'foreign'))),
    );
    await expectLater(
      repo.accountStatement(
        tenantId: 'tenant',
        accountId: 'account',
        from: DateTime.utc(2026, 11),
        to: DateTime.utc(2026, 12),
      ),
      throwsA(isA<ApiException>()),
    );
    expect(await store.cached('tenant', 'account-statement'), isEmpty);
  });
  test('BRL formatting preserves amount, grouping and negative sign', () {
    expect(financialMoney(1234.56, 'BRL'), 'R\$ 1.234,56');
    expect(financialMoney(-1234.56, 'BRL'), '-R\$ 1.234,56');
  });
  for (final kind in ['normal', 'transfer', 'local', 'cancelled']) {
    testWidgets('transaction details expose only supported actions: $kind', (
      tester,
    ) async {
      final transaction = TransactionSummary(
        id: kind == 'local' ? 'local-tx' : 'tx',
        accountId: 'account',
        categoryId: 'category',
        amount: 10,
        currency: 'BRL',
        flow: kind == 'transfer' ? 'Transfer' : 'Expense',
        status: kind == 'cancelled' ? 'Cancelled' : 'Posted',
        occurredAt: DateTime(2026, 11, 2),
        description: 'Descrição sintética',
        version: 1,
        entryType: kind == 'transfer' ? 'Transfer' : 'Transaction',
        sourceAccountId: 'account',
        destinationAccountId: 'destination',
      );
      await tester.pumpWidget(
        MaterialApp(
          home: Scaffold(
            body: TransactionDetailsSheet(
              transaction: transaction,
              canModify: true,
              accountName: 'Conta de teste',
              categoryName: 'Alimentação',
              sourceName: 'Origem sintética',
              destinationName: 'Destino sintético',
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('Data da operação'), findsOneWidget);
      expect(
        find.text('Editar valor e descrição'),
        kind == 'normal' ? findsOneWidget : findsNothing,
      );
      if (kind == 'transfer') {
        expect(find.text('Origem sintética'), findsOneWidget);
        expect(find.text('Destino sintético'), findsOneWidget);
      } else {
        expect(find.text('Alimentação'), findsOneWidget);
        expect(find.text('Conta de teste'), findsOneWidget);
      }
      expect(tester.takeException(), isNull);
    });
  }
  testWidgets(
    'account details use API totals and navigate to enriched transaction sheet',
    (tester) async {
      final (repo, _) = await fixtures.setup(
        90,
        MockClient((_) async => envelope(statement())),
      );
      final a = AccountSummary.fromJson(
        Map<String, dynamic>.from(statement()['account'] as Map),
      );
      await tester.pumpWidget(
        MaterialApp(
          home: AccountDetailsPage(
            repository: repo,
            tenantId: 'tenant',
            initialAccount: a,
            accounts: [a],
            categories: const [],
            onMaintain: (_) async {},
            onIncome: () async {},
            onExpense: () async {},
            onTransfer: () async {},
            onEdit: (_, _) async {},
            onCancel: (_, _) async {},
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('Saldo atual da API'), findsOneWidget);
      await tester.scrollUntilVisible(
        find.text('Despesa sintética'),
        350,
        scrollable: find.byType(Scrollable).first,
      );
      await Scrollable.ensureVisible(
        tester.element(find.text('Despesa sintética')),
        alignment: 0.5,
      );
      await tester.pumpAndSettle();
      expect(find.text('Despesa sintética').hitTestable(), findsOneWidget);
      await tester.tap(find.text('Despesa sintética'));
      await tester.pumpAndSettle();
      expect(find.text('Alimentação'), findsOneWidget);
      expect(find.text('Data da operação'), findsOneWidget);
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'card payment ledger detail is read-only and retains booking information',
    (tester) async {
      final data = Map<String, dynamic>.from(
        jsonDecode(jsonEncode(statement())) as Map,
      );
      final row = ((data['entries'] as Map)['items'] as List).first as Map;
      row['transaction'] = null;
      row['kind'] = 'CardPayment';
      row['description'] = 'Pagamento sintético';
      final (repo, _) = await fixtures.setup(
        90,
        MockClient((_) async => envelope(data)),
      );
      final a = AccountSummary.fromJson(
        Map<String, dynamic>.from(data['account'] as Map),
      );
      await tester.pumpWidget(
        MaterialApp(
          home: AccountDetailsPage(
            repository: repo,
            tenantId: 'tenant',
            initialAccount: a,
            accounts: [a],
            categories: const [],
            onMaintain: (_) async {},
            onIncome: () async {},
            onExpense: () async {},
            onTransfer: () async {},
            onEdit: (_, _) async {},
            onCancel: (_, _) async {},
          ),
        ),
      );
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(
        find.text('Pagamento sintético'),
        300,
        scrollable: find.byType(Scrollable).first,
      );
      await Scrollable.ensureVisible(
        tester.element(find.text('Pagamento sintético')),
        alignment: .5,
      );
      await tester.pumpAndSettle();
      await tester.tap(find.text('Pagamento sintético'));
      await tester.pumpAndSettle();
      expect(find.text('Registro contábil'), findsOneWidget);
      expect(find.text('Editar valor e descrição'), findsNothing);
      expect(find.text('Estornar lançamento'), findsNothing);
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'account detail remains readable at narrow width and large text',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(320, 700));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      final data = statement(balance: -1234567890.12);
      final (repo, _) = await fixtures.setup(
        90,
        MockClient((_) async => envelope(data)),
      );
      final a = AccountSummary.fromJson(
        Map<String, dynamic>.from(data['account'] as Map),
      );
      await tester.pumpWidget(
        MaterialApp(
          builder: (context, child) => MediaQuery(
            data: MediaQuery.of(
              context,
            ).copyWith(textScaler: TextScaler.linear(2)),
            child: child!,
          ),
          home: AccountDetailsPage(
            repository: repo,
            tenantId: 'tenant',
            initialAccount: a,
            accounts: [a],
            categories: const [],
            onMaintain: (_) async {},
            onIncome: () async {},
            onExpense: () async {},
            onTransfer: () async {},
            onEdit: (_, _) async {},
            onCancel: (_, _) async {},
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text(r'-R$ 1.234.567.890,12'), findsWidgets);
      expect(tester.takeException(), isNull);
    },
  );
}
