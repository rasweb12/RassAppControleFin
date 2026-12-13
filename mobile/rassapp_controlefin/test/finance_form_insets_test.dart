import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:rassapp_controlefin/features/home/finance_forms.dart';
import 'fin03_expense_test.dart' as fixtures;

void main() {
  for (final kind in [
    'account',
    'category',
    'income',
    'expense',
    'goal',
    'transfer',
  ]) {
    for (final inset in [24.0, 48.0]) {
      for (final keyboard in [0.0, 300.0]) {
        testWidgets(
          '$kind inset=$inset keyboard=$keyboard keeps submit accessible',
          (tester) async {
            tester.view.physicalSize = const Size(400, 800);
            tester.view.devicePixelRatio = 1;
            tester.view.viewPadding = FakeViewPadding(top: 24, bottom: inset);
            tester.view.padding = FakeViewPadding(top: 24, bottom: inset);
            addTearDown(tester.view.resetPhysicalSize);
            addTearDown(tester.view.resetDevicePixelRatio);
            addTearDown(tester.view.resetViewPadding);
            addTearDown(tester.view.resetPadding);
            addTearDown(tester.view.resetViewInsets);
            await tester.pumpWidget(
              MaterialApp(
                home: Builder(
                  builder: (context) => Scaffold(
                    body: TextButton(
                      onPressed: () {
                        switch (kind) {
                          case 'account':
                            showAccountForm(context);
                          case 'category':
                            showCategoryForm(context);
                          case 'income':
                          case 'expense':
                            showTransactionForm(
                              context,
                              flow: kind == 'income' ? 'Income' : 'Expense',
                              accounts: [fixtures.account(100)],
                              categories: [fixtures.category],
                              onCreateCategory: (_) async => null,
                            );
                          case 'goal':
                            showGoalForm(context);
                          case 'transfer':
                            showTransferForm(context, [fixtures.account(100)]);
                        }
                      },
                      child: const Text('Abrir'),
                    ),
                  ),
                ),
              ),
            );
            await tester.tap(find.text('Abrir'));
            await tester.pumpAndSettle();
            if (keyboard > 0) {
              await tester.ensureVisible(find.byType(TextFormField).first);
              await tester.tap(find.byType(TextFormField).first);
              tester.view.viewInsets = FakeViewPadding(bottom: keyboard);
              tester.view.padding = const FakeViewPadding(top: 24);
              await tester.pumpAndSettle();
            }
            final submit = find.byType(FilledButton).last;
            await tester.ensureVisible(submit);
            await tester.pumpAndSettle();
            final visibleBottom = 800 - (keyboard > 0 ? keyboard : inset);
            expect(
              tester.getRect(submit).bottom,
              lessThanOrEqualTo(visibleBottom),
            );
            expect(submit.hitTestable(), findsOneWidget);
            expect(
              tester.getRect(find.byType(SingleChildScrollView).last).bottom,
              lessThanOrEqualTo(visibleBottom),
            );
            // The focused field remains reachable when scrolling back from submit.
            await tester.ensureVisible(find.byType(TextFormField).first);
            await tester.pumpAndSettle();
            expect(
              find.byType(TextFormField).first.hitTestable(),
              findsOneWidget,
            );
            expect(
              tester.getRect(find.byType(SingleChildScrollView).last).top,
              greaterThanOrEqualTo(24),
            );
            expect(tester.takeException(), isNull);
            await tester.pumpWidget(const SizedBox());
            await tester.pumpAndSettle();
          },
        );
      }
    }
  }
}
