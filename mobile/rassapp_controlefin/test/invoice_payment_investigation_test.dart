import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:rassapp_controlefin/features/finance/finance_repository.dart';
import 'fin03_expense_test.dart' as fixtures;

void main() {
  for (final payment in [1000, 3011.89]) {
    test(
      'partial payment $payment is sent unchanged with account and invoice versions',
      () async {
        var calls = 0;
        final (repo, store) = await fixtures.setup(
          3011.89,
          MockClient((request) async {
            calls++;
            final payload = jsonDecode(request.body) as Map<String, dynamic>;
            expect(
              request.url.path,
              '/api/v1/credit-card-invoices/invoice/payments',
            );
            expect(request.headers['x-tenant-id'], 'tenant');
            expect(payload['amount'], payment);
            expect(payload['accountId'], 'account');
            expect(payload['accountVersion'], 1);
            expect(payload['invoiceVersion'], 3);
            expect(payload['currency'], 'BRL');
            expect(payload['operationId'], isNotEmpty);
            return http.Response(
              '{"success":true,"data":{"resourceId":"invoice","version":4}}',
              200,
            );
          }),
        );
        final invoice = CreditCardInvoiceSummary(
          id: 'invoice',
          cardId: 'card',
          competence: DateTime(2026, 12, 1),
          closingDate: DateTime(2026, 12, 5),
          dueDate: DateTime(2026, 12, 10),
          totalAmount: 3014.57,
          paidAmount: 1,
          currency: 'BRL',
          status: 'PartiallyPaid',
          version: 3,
        );
        expect(
          await repo.payCreditCardInvoice(
            tenantId: 'tenant',
            invoice: invoice,
            account: fixtures.account(3011.89),
            amount: payment,
          ),
          FinanceWriteState.applied,
        );
        expect(calls, 1);
        expect(await store.pendingCount('tenant'), 0);
      },
    );
  }
}
