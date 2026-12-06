import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:rassapp_controlefin/core/widgets/finance_page_scaffold.dart';

void main() {
  for (final inset in [24.0, 48.0]) {
    testWidgets(
      'action and navigation never cover scrolling rows, inset=$inset',
      (tester) async {
        await tester.binding.setSurfaceSize(const Size(400, 800));
        addTearDown(() => tester.binding.setSurfaceSize(null));
        var actionCount = 0;
        await tester.pumpWidget(
          MaterialApp(
            builder: (context, child) => MediaQuery(
              data: MediaQuery.of(context).copyWith(
                padding: EdgeInsets.only(bottom: inset),
                viewPadding: EdgeInsets.only(bottom: inset),
              ),
              child: child!,
            ),
            home: FinancePageScaffold(
              appBar: AppBar(title: const Text('Transações')),
              primaryAction: FloatingActionButton(
                onPressed: () => actionCount++,
                child: const Icon(Icons.add),
              ),
              bottomNavigationBar: NavigationBar(
                destinations: const [
                  NavigationDestination(
                    icon: Icon(Icons.home),
                    label: 'Início',
                  ),
                  NavigationDestination(
                    icon: Icon(Icons.receipt),
                    label: 'Transações',
                  ),
                ],
              ),
              body: ListView.builder(
                itemCount: 40,
                itemExtent: 100,
                itemBuilder: (_, i) => ListTile(
                  title: Text('Lançamento $i'),
                  trailing: Text('R\$ $i,00'),
                ),
              ),
            ),
          ),
        );
        await tester.pumpAndSettle();
        final viewport = tester.getRect(find.byType(ListView));
        final action = tester.getRect(find.byType(FloatingActionButton));
        final navigation = tester.getRect(find.byType(NavigationBar));
        expect(viewport.bottom, lessThanOrEqualTo(action.top));
        expect(action.bottom, lessThanOrEqualTo(navigation.top));
        expect(navigation.bottom, lessThanOrEqualTo(800 - inset));
        // Test intermediate positions, not just the bottom padding of the list.
        for (var i = 0; i < 5; i++) {
          await tester.drag(find.byType(ListView), const Offset(0, -157));
          await tester.pumpAndSettle();
          expect(
            tester.getRect(find.byType(ListView)).overlaps(action),
            isFalse,
          );
        }
        await tester.scrollUntilVisible(find.text('Lançamento 39'), 400);
        await Scrollable.ensureVisible(
          tester.element(find.text('Lançamento 39')),
          alignment: 1,
        );
        await tester.pumpAndSettle();
        expect(find.text('R\$ 39,00').hitTestable(), findsOneWidget);
        expect(
          tester.getRect(find.text('R\$ 39,00')).bottom,
          lessThanOrEqualTo(viewport.bottom),
        );
        await tester.tap(find.byType(FloatingActionButton));
        await tester.pump();
        expect(actionCount, 1);
        expect(tester.takeException(), isNull);
      },
    );

    testWidgets('detail viewport excludes system navigation, inset=$inset', (
      tester,
    ) async {
      await tester.binding.setSurfaceSize(const Size(400, 800));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      await tester.pumpWidget(
        MaterialApp(
          builder: (context, child) => MediaQuery(
            data: MediaQuery.of(context).copyWith(
              padding: EdgeInsets.only(bottom: inset),
              viewPadding: EdgeInsets.only(bottom: inset),
            ),
            child: child!,
          ),
          home: FinancePageScaffold(
            appBar: AppBar(title: const Text('Conta')),
            body: ListView(
              children: [
                const SizedBox(height: 1000),
                const Text('Saldo ao fim do período'),
                TextButton(onPressed: () {}, child: const Text('Próxima')),
              ],
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(tester.getRect(find.byType(ListView)).bottom, 800 - inset);
      await tester.scrollUntilVisible(find.text('Próxima'), 400);
      await tester.pumpAndSettle();
      expect(find.text('Próxima').hitTestable(), findsOneWidget);
      expect(
        tester.getRect(find.text('Próxima')).bottom,
        lessThanOrEqualTo(800 - inset),
      );
      expect(tester.takeException(), isNull);
    });
  }
}
