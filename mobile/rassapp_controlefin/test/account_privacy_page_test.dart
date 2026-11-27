import 'dart:io';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:rassapp_controlefin/core/network/api_client.dart';
import 'package:rassapp_controlefin/features/auth/account_privacy_page.dart';
import 'package:rassapp_controlefin/features/auth/auth_controller.dart';
import 'fin03_expense_test.dart' as fixtures;

const pending =
    '{"success":true,"data":{"requestId":"synthetic-request","status":"Pending","requestedAt":"2026-11-27T12:00:00Z"}}';
const empty = '{"success":true,"data":null}';

Future<AuthController> open(WidgetTester tester, http.Client client) async {
  final auth = AuthController(
    ApiClient(client: client),
    fixtures.MemoryStore(),
  );
  await auth.restore();
  await tester.pumpWidget(
    MaterialApp(home: AccountPrivacyPage(authController: auth)),
  );
  await tester.pumpAndSettle();
  return auth;
}

Future<void> confirm(WidgetTester tester) async {
  await tester.tap(find.text('Solicitar exclusão'));
  await tester.pumpAndSettle();
  expect(
    tester
        .widget<FilledButton>(
          find.widgetWithText(FilledButton, 'Registrar pedido'),
        )
        .onPressed,
    isNull,
  );
  await tester.enterText(find.byType(TextField), 'EXCLUIR');
  await tester.pump();
  await tester.tap(find.text('Registrar pedido'));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('cancel confirmation does not send request or clear session', (
    tester,
  ) async {
    var posts = 0;
    final auth = await open(
      tester,
      MockClient((request) async {
        if (request.method == 'POST') posts++;
        return http.Response(empty, 200);
      }),
    );
    await tester.tap(find.text('Solicitar exclusão'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), 'EXCLUIR');
    await tester.tap(find.text('Cancelar'));
    await tester.pumpAndSettle();
    expect(posts, 0);
    expect(auth.isAuthenticated, isTrue);
    expect(find.text('Solicitar exclusão'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });
  testWidgets(
    'records pending protocol and restores it on reopening without another POST',
    (tester) async {
      var posts = 0;
      var stored = false;
      final client = MockClient((request) async {
        expect(request.url.path, '/api/v1/account/deletion-request');
        expect(request.headers['x-tenant-id'], isNull);
        if (request.method == 'POST') {
          posts++;
          expect(request.body, '{"confirmation":"EXCLUIR"}');
          stored = true;
          return http.Response(pending, 202);
        }
        return http.Response(stored ? pending : empty, 200);
      });
      final auth = await open(tester, client);
      await confirm(tester);
      expect(posts, 1);
      expect(find.text('Solicitação pendente'), findsOneWidget);
      expect(find.text('Sua conta ainda não foi excluída.'), findsOneWidget);
      expect(auth.isAuthenticated, isTrue);
      await tester.pumpWidget(const SizedBox());
      await tester.pumpWidget(
        MaterialApp(home: AccountPrivacyPage(authController: auth)),
      );
      await tester.pumpAndSettle();
      expect(find.text('Solicitação pendente'), findsOneWidget);
      expect(posts, 1);
      expect(auth.session.subject, 'synthetic');
      expect(tester.takeException(), isNull);
    },
  );
  testWidgets(
    'server failure never displays a registered or completed deletion',
    (tester) async {
      final auth = await open(
        tester,
        MockClient(
          (request) async => request.method == 'POST'
              ? http.Response(
                  '{"success":false,"error":{"message":"Serviço indisponível."}}',
                  503,
                )
              : http.Response(empty, 200),
        ),
      );
      await confirm(tester);
      expect(find.text('Serviço indisponível.'), findsOneWidget);
      expect(find.text('Solicitação pendente'), findsNothing);
      expect(auth.isAuthenticated, isTrue);
    },
  );
  testWidgets(
    'lost response can be recovered by GET without a duplicate submission',
    (tester) async {
      var stored = false;
      var posts = 0;
      final auth = await open(
        tester,
        MockClient((request) async {
          if (request.method == 'POST') {
            posts++;
            stored = true;
            throw const SocketException('offline');
          }
          return http.Response(stored ? pending : empty, 200);
        }),
      );
      await confirm(tester);
      expect(find.text('Solicitação pendente'), findsNothing);
      await tester.tap(find.text('Consultar novamente'));
      await tester.pumpAndSettle();
      expect(find.text('Solicitação pendente'), findsOneWidget);
      expect(posts, 1);
      expect(auth.isAuthenticated, isTrue);
    },
  );
}
