import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:rassapp_controlefin/features/finance/finance_repository.dart';
import 'package:rassapp_controlefin/features/finance/credit_card_payment_dialog.dart';
import 'package:rassapp_controlefin/features/finance/credit_card_corrections_page.dart';
import 'fin03_expense_test.dart' as fixtures;

const card = CreditCardSummary(
  id: 'card',
  name: 'Nubank synthetic',
  currency: 'BRL',
  limit: 2600,
  outstanding: 2600,
  closingDay: 2,
  dueDay: 9,
  version: 1,
  archived: false,
);
CreditCardInvoiceSummary invoice(num total) => CreditCardInvoiceSummary(
  id: 'invoice',
  cardId: 'card',
  competence: DateTime(2026, 12, 1),
  closingDate: DateTime(2026, 12, 2),
  dueDate: DateTime(2026, 12, 9),
  totalAmount: total,
  paidAmount: 0,
  currency: 'BRL',
  status: 'Open',
  version: 1,
);
Future<void> open(
  WidgetTester tester,
  Widget dialog,
  void Function(Object?) result,
) async {
  await tester.pumpWidget(
    MaterialApp(
      home: Builder(
        builder: (context) => TextButton(
          onPressed: () async {
            result(
              await showDialog<Object?>(
                context: context,
                builder: (_) => dialog,
              ),
            );
          },
          child: const Text('Abrir'),
        ),
      ),
    ),
  );
  await tester.tap(find.text('Abrir'));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets(
    'cancelling a logical purchase deletion saves nothing and preserves navigation',
    (tester) async {
      var calls = 0;
      final (repo, store) = await fixtures.setup(
        0,
        MockClient((_) async {
          calls++;
          return http.Response('{}', 500);
        }),
      );
      final actual = CardPurchaseDetail(
        id: 'purchase',
        cardId: 'card',
        categoryId: 'category',
        description: 'Synthetic',
        amount: 2600,
        currency: 'BRL',
        purchasedOn: DateTime(2026, 11, 15),
        installmentCount: 1,
        cancelled: false,
        version: 1,
        installments: [
          CardInstallmentDetail(
            'part',
            'invoice',
            1,
            2600,
            DateTime(2026, 12, 1),
            'Scheduled',
          ),
        ],
      );
      Object? result;
      await open(
        tester,
        CardCorrectionDialog(
          repository: repo,
          tenantId: 'tenant',
          card: card,
          invoices: [invoice(2600)],
          categories: const [fixtures.category],
          action: CardCorrectionAction.cancelPurchase,
          purchase: actual,
        ),
        (v) => result = v,
      );
      await tester.enterText(
        find.byType(TextFormField),
        'Synthetic cancellation reason',
      );
      await tester.tap(find.text('Voltar'));
      await tester.pumpAndSettle();
      expect(result, false);
      expect(calls, 0);
      expect(await store.pendingCount('tenant'), 0);
      expect(find.text('Abrir'), findsOneWidget);
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'payment accepts 3011.89 above purchase limit and preserves chosen account',
    (tester) async {
      Object? result;
      await open(
        tester,
        CardInvoicePaymentDialog(
          invoice: invoice(3011.89),
          accounts: [fixtures.account(3011.89)],
        ),
        (v) => result = v,
      );
      await tester.ensureVisible(find.widgetWithText(FilledButton, 'Pagar'));
      await tester.tap(find.widgetWithText(FilledButton, 'Pagar'));
      await tester.pumpAndSettle();
      expect(result, isA<CardInvoicePaymentInput>());
      expect((result as CardInvoicePaymentInput).amount, 3011.89);
      expect((result as CardInvoicePaymentInput).account.id, 'account');
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'payment refuses overpayment and cancelling focused input is safe',
    (tester) async {
      Object? result = 'not completed';
      await open(
        tester,
        CardInvoicePaymentDialog(
          invoice: invoice(3011.89),
          accounts: [fixtures.account(3011.89)],
        ),
        (v) => result = v,
      );
      await tester.enterText(find.byType(TextFormField), '3014,57');
      await tester.tap(find.widgetWithText(FilledButton, 'Pagar'));
      await tester.pumpAndSettle();
      expect(
        find.text('Informe valor positivo até o saldo devido.'),
        findsOneWidget,
      );
      expect(result, 'not completed');
      await tester.tap(find.text('Cancelar'));
      await tester.pumpAndSettle();
      expect(result, isNull);
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'fee correction retries the same operation without enqueueing or duplicate submission',
    (tester) async {
      final requests = <Map<String, dynamic>>[];
      final (repo, store) = await fixtures.setup(
        0,
        MockClient((request) async {
          requests.add(jsonDecode(request.body) as Map<String, dynamic>);
          if (requests.length == 1) {
            throw const SocketException('synthetic offline');
          }
          return http.Response(
            '{"success":true,"data":{"resourceId":"charge","version":2}}',
            200,
          );
        }),
      );
      Object? result;
      await open(
        tester,
        CardCorrectionDialog(
          repository: repo,
          tenantId: 'tenant',
          card: card,
          invoices: [invoice(2600)],
          categories: const [fixtures.category],
          action: CardCorrectionAction.addCharge,
        ),
        (v) => result = v,
      );
      await tester.enterText(find.byType(TextFormField).at(0), '411,89');
      await tester.enterText(
        find.byType(TextFormField).at(1),
        'Synthetic interest',
      );
      await tester.tap(find.text('Salvar correção'));
      await tester.pumpAndSettle();
      expect(requests, hasLength(1));
      expect(requests.single['amount'], 411.89);
      expect(requests.single['kind'], 'Interest');
      expect(requests.single['cardVersion'], 1);
      await tester.tap(find.text('Reenviar mesma operação'));
      await tester.pumpAndSettle();
      expect(requests, hasLength(2));
      expect(requests[1], requests[0]);
      expect(result, true);
      expect(await store.pendingCount('tenant'), 0);
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'busy fee confirmation sends only once and cannot be cancelled midway',
    (tester) async {
      final response = Completer<http.Response>();
      var calls = 0;
      final (repo, _) = await fixtures.setup(
        0,
        MockClient((_) {
          calls++;
          return response.future;
        }),
      );
      await open(
        tester,
        CardCorrectionDialog(
          repository: repo,
          tenantId: 'tenant',
          card: card,
          invoices: [invoice(2600)],
          categories: const [fixtures.category],
          action: CardCorrectionAction.addCharge,
        ),
        (_) {},
      );
      await tester.enterText(find.byType(TextFormField).at(0), '414,57');
      await tester.enterText(
        find.byType(TextFormField).at(1),
        'Synthetic interest',
      );
      await tester.tap(find.text('Salvar correção'));
      await tester.tap(find.text('Salvar correção'));
      await tester.pump();
      expect(calls, 1);
      expect(
        tester
            .widget<TextButton>(find.widgetWithText(TextButton, 'Voltar'))
            .onPressed,
        isNull,
      );
      response.complete(
        http.Response(
          '{"success":true,"data":{"resourceId":"charge","version":2}}',
          200,
        ),
      );
      await tester.pumpAndSettle();
      expect(calls, 1);
    },
  );
  test(
    'payment date is a civil day and charges are separate from credit usage',
    () async {
      final (repo, _) = await fixtures.setup(
        3011.89,
        MockClient((r) async {
          final body = jsonDecode(r.body) as Map<String, dynamic>;
          expect(body['occurredAt'], '2026-11-27T12:00:00.000Z');
          expect(body['amount'], 3011.89);
          return http.Response(
            '{"success":true,"data":{"resourceId":"invoice","version":2}}',
            200,
          );
        }),
      );
      await repo.payCreditCardInvoice(
        tenantId: 'tenant',
        invoice: invoice(3011.89),
        account: fixtures.account(3011.89),
        amount: 3011.89,
        occurredAt: DateTime(2026, 11, 27),
      );
      final loaded = CreditCardSummary.fromJson({
        'id': 'card',
        'name': 'Synthetic',
        'currency': 'BRL',
        'limit': 2600,
        'outstanding': 2600,
        'closingDay': 2,
        'dueDay': 9,
        'version': 1,
        'chargesOutstanding': 411.89,
      });
      expect(loaded.availableLimit, 0);
      expect(loaded.totalOutstanding, 3011.89);
    },
  );
}
