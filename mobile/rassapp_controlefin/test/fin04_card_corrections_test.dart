import 'dart:io';
import 'dart:convert';
import 'package:http/http.dart' as http;
import 'package:flutter_test/flutter_test.dart';
import 'package:http/testing.dart';
import 'fin03_expense_test.dart' as fixtures;
import 'package:rassapp_controlefin/features/finance/finance_repository.dart';

Map<String, dynamic> invoice(String id, String card) => {
  'id': id,
  'cardId': card,
  'competence': '2026-12-01',
  'closingDate': '2026-12-02',
  'dueDate': '2026-12-09',
  'totalAmount': 3011.89,
  'paidAmount': 0,
  'currency': 'BRL',
  'status': 'Open',
  'version': 1,
};
void main() {
  test(
    'purchase civil date is explicit and does not cross the billing closing day',
    () async {
      final (repo, _) = await fixtures.setup(
        0,
        MockClient((request) async {
          final body = jsonDecode(request.body) as Map<String, dynamic>;
          expect(body['occurredAt'], '2026-11-02T12:00:00.000Z');
          expect(body['amount'], 2600);
          expect(body['installmentCount'], 1);
          return http.Response(
            '{"success":true,"data":{"resourceId":"purchase","version":2}}',
            200,
          );
        }),
      );
      await repo.createCreditCardPurchase(
        tenantId: 'tenant',
        card: const CreditCardSummary(
          id: 'card',
          name: 'Synthetic',
          currency: 'BRL',
          limit: 2600,
          outstanding: 0,
          closingDay: 2,
          dueDay: 9,
          version: 1,
          archived: false,
        ),
        category: fixtures.category,
        amount: 2600,
        description: 'Synthetic dated purchase',
        installmentCount: 1,
        occurredAt: DateTime(2026, 11, 2, 23, 30),
      );
    },
  );
  test(
    'offline invoice cache never displays a different card invoice',
    () async {
      final (repo, store) = await fixtures.setup(
        0,
        MockClient((_) => throw const SocketException('synthetic offline')),
      );
      await store.cacheOne(
        'tenant',
        'cardInvoice',
        invoice('nubank-invoice', 'nubank'),
      );
      await store.cacheOne(
        'tenant',
        'cardInvoice',
        invoice('other-invoice', 'other-card'),
      );
      final result = await repo.creditCardInvoices(
        tenantId: 'tenant',
        cardId: 'nubank',
      );
      expect(result.map((x) => x.id), ['nubank-invoice']);
      expect(
        await repo.creditCardInvoices(tenantId: 'tenant', cardId: 'no-cache'),
        isEmpty,
      );
    },
  );
}
