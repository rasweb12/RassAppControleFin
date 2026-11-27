import 'finance_repository.dart';

/// Snapshot of pending common transactions up to an inclusive civil day.
/// Posted entries already belong to the realized balance, never to this sum.
class ExpenseProjection {
  const ExpenseProjection(
    this.pendingIncome,
    this.pendingExpense,
    this.balance,
  );
  final num pendingIncome;
  final num pendingExpense;
  final num balance;

  static ExpenseProjection calculate({
    required AccountSummary account,
    required Iterable<TransactionSummary> transactions,
    required DateTime through,
    num draftExpense = 0,
  }) {
    final end = DateTime(through.year, through.month, through.day);
    var incomeCents = 0;
    var expenseCents = 0;
    final unique = {for (final item in transactions) item.id: item};
    for (final item in unique.values) {
      final day = DateTime(
        item.occurredAt.year,
        item.occurredAt.month,
        item.occurredAt.day,
      );
      if (item.accountId != account.id ||
          item.currency != account.currency ||
          item.status != 'Pending' ||
          item.isTransfer ||
          day.isAfter(end)) {
        continue;
      }
      final cents = (item.amount * 100).round();
      if (item.flow == 'Income') incomeCents += cents;
      if (item.flow == 'Expense') expenseCents += cents;
    }
    return ExpenseProjection(
      incomeCents / 100,
      expenseCents / 100,
      ((account.balance * 100).round() +
              incomeCents -
              expenseCents -
              (draftExpense * 100).round()) /
          100,
    );
  }
}
