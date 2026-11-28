import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:rassapp_controlefin/features/home/finance_forms.dart';

void main() {
  for (final confirm in [false, true]) {
    testWidgets('reversal confirms only through explicit Estornar: $confirm', (
      tester,
    ) async {
      bool? result;
      var completed = false;
      await tester.pumpWidget(
        MaterialApp(
          home: Builder(
            builder: (context) {
              return TextButton(
                onPressed: () async {
                  result = await showTransactionReversalConfirmation(context);
                  completed = true;
                },
                child: const Text('Abrir'),
              );
            },
          ),
        ),
      );
      await tester.tap(find.text('Abrir'));
      await tester.pumpAndSettle();
      expect(find.widgetWithText(FilledButton, 'Estornar'), findsOneWidget);
      expect(find.widgetWithText(TextButton, 'Voltar'), findsOneWidget);
      expect(completed, isFalse);
      await tester.tap(find.text(confirm ? 'Estornar' : 'Voltar'));
      await tester.pumpAndSettle();
      expect(result, confirm);
      expect(completed, isTrue);
      expect(find.text('Abrir'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });
  }
}
