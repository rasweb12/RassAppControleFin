import 'dart:math';

import 'package:flutter/foundation.dart';

import '../../core/network/api_client.dart';
import '../../core/storage/offline_finance_store.dart';
import '../auth/auth_controller.dart';
import '../synchronization/finance_sync_service.dart';

part 'credit_card_corrections_repository.dart';
part 'account_statement_repository.dart';

enum FinanceWriteState { applied, pending }

class TenantSummary {
  const TenantSummary({
    required this.id,
    required this.name,
    required this.role,
  });
  final String id;
  final String name;
  final String role;

  factory TenantSummary.fromJson(Map<String, dynamic> json) => TenantSummary(
    id: json['id'] as String,
    name: json['name'] as String,
    role: json['role'] as String,
  );
}

class ProfileSummary {
  const ProfileSummary({
    required this.id,
    required this.displayName,
    required this.version,
  });

  final String id;
  final String displayName;
  final int version;

  factory ProfileSummary.fromJson(Map<String, dynamic> json) => ProfileSummary(
    id: json['id'] as String,
    displayName: json['displayName'] as String,
    version: json['version'] as int,
  );
}

class DashboardMetric {
  const DashboardMetric({
    required this.currency,
    required this.netWorth,
    required this.income,
    required this.expense,
    required this.savingsRate,
    required this.budgetUsed,
    required this.activeGoals,
  });
  final String currency;
  final num netWorth;
  final num income;
  final num expense;
  final num savingsRate;
  final num budgetUsed;
  final int activeGoals;

  factory DashboardMetric.fromJson(Map<String, dynamic> json) =>
      DashboardMetric(
        currency: json['currency'] as String,
        netWorth: json['netWorth'] as num,
        income: json['income'] as num,
        expense: json['expense'] as num,
        savingsRate: json['savingsRate'] as num,
        budgetUsed: json['budgetUsed'] as num,
        activeGoals: json['activeGoals'] as int,
      );
}

class PayYourselfFirstPlanSummary {
  const PayYourselfFirstPlanSummary({
    required this.id,
    required this.currentRate,
    required this.goalRate,
    required this.effectiveFrom,
    required this.version,
  });

  final String id;
  final num currentRate;
  final num? goalRate;
  final DateTime effectiveFrom;
  final int version;

  factory PayYourselfFirstPlanSummary.fromJson(Map<String, dynamic> json) =>
      PayYourselfFirstPlanSummary(
        id: json['id'] as String,
        currentRate: json['currentRate'] as num,
        goalRate: json['goalRate'] as num?,
        effectiveFrom: DateTime.parse(json['effectiveFrom'] as String),
        version: json['version'] as int,
      );
}

/// A persisted allocation used by the non-mutating "Primeiro Me Pago"
/// simulation.  It is backed by the existing target-portfolio API rather
/// than a second, divergent investment configuration.
class TargetPortfolioAllocationSummary {
  const TargetPortfolioAllocationSummary({
    required this.id,
    required this.investmentAssetId,
    required this.key,
    required this.assetClass,
    required this.weight,
    required this.version,
  });

  final String id;
  final String? investmentAssetId;
  final String key;
  final String assetClass;
  final num weight;
  final int version;

  bool get isPendingLocal => id.startsWith('local-');

  factory TargetPortfolioAllocationSummary.fromJson(
    Map<String, dynamic> json,
  ) => TargetPortfolioAllocationSummary(
    id: json['id'] as String,
    investmentAssetId: json['investmentAssetId'] as String?,
    key: json['key'] as String,
    assetClass: json['assetClass'] as String,
    weight: json['weight'] as num,
    version: json['version'] as int,
  );

  Map<String, dynamic> toRequestJson() => {
    'id': isPendingLocal ? null : id,
    'version': isPendingLocal ? null : version,
    'investmentAssetId': investmentAssetId,
    'key': key,
    'assetClass': assetClass,
    'weight': weight,
  };
}

class AccountSummary {
  const AccountSummary({
    required this.id,
    required this.name,
    required this.currency,
    required this.balance,
    required this.version,
    required this.archived,
    this.overdraftLimit = 0,
    this.accountType = 'Bank',
    this.subtype,
    this.institution,
    this.includeInNetWorth = true,
  });
  final String id;
  final String name;
  final String currency;
  final num balance;
  final int version;
  final bool archived;
  final num overdraftLimit;
  final String accountType;
  final String? subtype;
  final String? institution;
  final bool includeInNetWorth;

  factory AccountSummary.fromJson(Map<String, dynamic> json) => AccountSummary(
    id: json['id'] as String,
    name: json['name'] as String,
    currency: json['currency'] as String,
    balance: json['balance'] as num,
    version: json['version'] as int,
    archived: json['isArchived'] as bool,
    overdraftLimit: json['overdraftLimit'] as num? ?? 0,
    accountType: json['accountType'] as String? ?? 'Bank',
    subtype: json['subtype'] as String?,
    institution: json['institution'] as String?,
    includeInNetWorth: json['includeInNetWorth'] as bool? ?? true,
  );
}

class CreditCardSummary {
  const CreditCardSummary({
    required this.id,
    required this.name,
    required this.currency,
    required this.limit,
    required this.outstanding,
    required this.closingDay,
    required this.dueDay,
    required this.version,
    required this.archived,
    this.chargesOutstanding = 0,
    this.institution = 'Não informado',
    this.brand,
    this.preferredPaymentAccountId,
    this.accentColor,
  });

  final String id;
  final String name;
  final String currency;
  final num limit;
  final num outstanding;
  final num chargesOutstanding;
  num get totalOutstanding => outstanding + chargesOutstanding;
  final int closingDay;
  final int dueDay;
  final int version;
  final bool archived;
  final String institution;
  final String? brand;
  final String? preferredPaymentAccountId;
  final String? accentColor;

  num get availableLimit => (limit - outstanding).clamp(0, limit);

  factory CreditCardSummary.fromJson(Map<String, dynamic> json) =>
      CreditCardSummary(
        id: json['id'] as String,
        name: json['name'] as String,
        currency: json['currency'] as String,
        limit: json['limit'] as num,
        outstanding: json['outstanding'] as num,
        chargesOutstanding: json['chargesOutstanding'] as num? ?? 0,
        closingDay: (json['closingDay'] as num).toInt(),
        dueDay: (json['dueDay'] as num).toInt(),
        version: (json['version'] as num?)?.toInt() ?? 0,
        archived: json['isArchived'] as bool? ?? false,
        institution: json['institution'] as String? ?? 'Não informado',
        brand: json['brand'] as String?,
        preferredPaymentAccountId: json['preferredPaymentAccountId'] as String?,
        accentColor: json['accentColor'] as String?,
      );
}

class CreditCardInvoiceSummary {
  const CreditCardInvoiceSummary({
    required this.id,
    required this.cardId,
    required this.competence,
    required this.closingDate,
    required this.dueDate,
    required this.totalAmount,
    required this.paidAmount,
    required this.currency,
    required this.status,
    required this.version,
    this.chargesAmount = 0,
    this.chargesPaidAmount = 0,
  });

  final String id;
  final String cardId;
  final DateTime competence;
  final DateTime closingDate;
  final DateTime dueDate;
  final num totalAmount;
  final num paidAmount;
  final num chargesAmount;
  final num chargesPaidAmount;
  final String currency;
  final String status;
  final int version;

  num get openAmount => (totalAmount - paidAmount).clamp(0, totalAmount);

  factory CreditCardInvoiceSummary.fromJson(Map<String, dynamic> json) =>
      CreditCardInvoiceSummary(
        id: json['id'] as String,
        cardId: json['cardId'] as String,
        competence: DateTime.parse(json['competence'] as String).toLocal(),
        closingDate: DateTime.parse(json['closingDate'] as String).toLocal(),
        dueDate: DateTime.parse(json['dueDate'] as String).toLocal(),
        totalAmount: json['totalAmount'] as num,
        paidAmount: json['paidAmount'] as num,
        chargesAmount: json['chargesAmount'] as num? ?? 0,
        chargesPaidAmount: json['chargesPaidAmount'] as num? ?? 0,
        currency: json['currency'] as String,
        status: json['status'] as String,
        version: (json['version'] as num).toInt(),
      );
}

class CategorySummary {
  const CategorySummary({
    required this.id,
    required this.name,
    required this.flow,
    required this.version,
    required this.archived,
  });
  final String id;
  final String name;
  final String flow;
  final int version;
  final bool archived;

  factory CategorySummary.fromJson(Map<String, dynamic> json) =>
      CategorySummary(
        id: json['id'] as String,
        name: json['name'] as String,
        flow: json['flow'] as String,
        version: json['version'] as int? ?? 0,
        archived: json['isArchived'] as bool,
      );
}

class GoalSummary {
  const GoalSummary({
    required this.id,
    required this.name,
    required this.targetAmount,
    required this.currentAmount,
    required this.currency,
    required this.targetDate,
    required this.status,
    required this.version,
  });
  final String id;
  final String name;
  final num targetAmount;
  final num currentAmount;
  final String currency;
  final DateTime? targetDate;
  final String status;
  final int version;

  double get progress => targetAmount == 0
      ? 0
      : (currentAmount / targetAmount).clamp(0, 1).toDouble();

  factory GoalSummary.fromJson(Map<String, dynamic> json) => GoalSummary(
    id: json['id'] as String,
    name: json['name'] as String,
    targetAmount: json['targetAmount'] as num,
    currentAmount: json['currentAmount'] as num,
    currency: json['currency'] as String,
    targetDate: json['targetDate'] == null
        ? null
        : DateTime.parse(json['targetDate'] as String).toLocal(),
    status: json['status'] as String,
    version: json['version'] as int,
  );
}

class ExpenseReductionGoalSummary {
  const ExpenseReductionGoalSummary({
    required this.id,
    required this.categoryId,
    required this.referenceAmount,
    required this.targetAmount,
    required this.actualExpense,
    required this.currency,
    required this.periodStart,
    required this.periodEnd,
    required this.version,
    required this.archived,
  });
  final String id;
  final String? categoryId;
  final num referenceAmount;
  final num targetAmount;
  final num actualExpense;
  final String currency;
  final DateTime periodStart;
  final DateTime periodEnd;
  final int version;
  final bool archived;

  num get requiredReduction => referenceAmount - targetAmount;
  num get achievedReduction =>
      (referenceAmount - actualExpense).clamp(0, requiredReduction);
  double get progress => requiredReduction == 0
      ? 0
      : (achievedReduction / requiredReduction).clamp(0, 1).toDouble();

  factory ExpenseReductionGoalSummary.fromJson(Map<String, dynamic> json) =>
      ExpenseReductionGoalSummary(
        id: json['id'] as String,
        categoryId: json['categoryId'] as String?,
        referenceAmount: json['referenceAmount'] as num,
        targetAmount: json['targetAmount'] as num,
        actualExpense: json['actualExpense'] as num,
        currency: json['currency'] as String,
        periodStart: DateTime.parse(json['periodStart'] as String).toLocal(),
        periodEnd: DateTime.parse(json['periodEnd'] as String).toLocal(),
        version: json['version'] as int,
        archived: json['isArchived'] as bool,
      );
}

class ExpenseReductionOpportunitySummary {
  const ExpenseReductionOpportunitySummary({
    required this.categoryId,
    required this.category,
    required this.currency,
    required this.recentExpense,
    required this.previousExpense,
    required this.increase,
    required this.suggestedReduction,
  });
  final String categoryId;
  final String category;
  final String currency;
  final num recentExpense;
  final num previousExpense;
  final num increase;
  final num suggestedReduction;

  factory ExpenseReductionOpportunitySummary.fromJson(
    Map<String, dynamic> json,
  ) => ExpenseReductionOpportunitySummary(
    categoryId: json['categoryId'] as String,
    category: json['category'] as String,
    currency: json['currency'] as String,
    recentExpense: json['recentExpense'] as num,
    previousExpense: json['previousExpense'] as num,
    increase: json['increase'] as num,
    suggestedReduction: json['suggestedReduction'] as num,
  );
}

class FinancialNotificationSummary {
  const FinancialNotificationSummary({
    required this.id,
    required this.type,
    required this.title,
    required this.message,
    required this.createdAt,
    required this.readAt,
    required this.version,
  });
  final String id;
  final String type;
  final String title;
  final String message;
  final DateTime createdAt;
  final DateTime? readAt;
  final int version;
  bool get isRead => readAt != null;
  factory FinancialNotificationSummary.fromJson(Map<String, dynamic> json) =>
      FinancialNotificationSummary(
        id: json['id'] as String,
        type: json['type'] as String,
        title: json['title'] as String,
        message: json['message'] as String,
        createdAt: DateTime.parse(json['createdAt'] as String).toLocal(),
        readAt: json['readAt'] == null
            ? null
            : DateTime.parse(json['readAt'] as String).toLocal(),
        version: json['version'] as int,
      );
}

String transactionStatusForDate(
  String flow,
  DateTime occurredAt,
  String requestedStatus,
) {
  final now = DateTime.now();
  final today = DateTime(now.year, now.month, now.day);
  final day = DateTime(occurredAt.year, occurredAt.month, occurredAt.day);
  return flow == 'Expense' && day.isAfter(today) ? 'Pending' : requestedStatus;
}

String transactionStatusForEdit(
  TransactionSummary original,
  DateTime occurredAt,
  String? requestedStatus,
) {
  final sameDay =
      original.occurredAt.year == occurredAt.year &&
      original.occurredAt.month == occurredAt.month &&
      original.occurredAt.day == occurredAt.day;
  // A legacy paid transaction with a future civil date remains paid when only
  // descriptive fields change. Only an explicit date/status edit can reverse it.
  if (sameDay &&
      (requestedStatus == null || requestedStatus == original.status)) {
    return original.status;
  }
  return transactionStatusForDate(
    original.flow,
    occurredAt,
    requestedStatus ?? original.status,
  );
}

class TransactionSummary {
  const TransactionSummary({
    required this.id,
    required this.accountId,
    required this.categoryId,
    required this.amount,
    required this.currency,
    required this.flow,
    required this.status,
    required this.occurredAt,
    required this.description,
    required this.version,
    this.entryType = 'Transaction',
    this.sourceAccountId,
    this.destinationAccountId,
  });
  final String id;
  final String accountId;
  final String categoryId;
  final num amount;
  final String currency;
  final String flow;
  final String status;
  final DateTime occurredAt;
  final String description;
  final int version;
  final String entryType;
  final String? sourceAccountId;
  final String? destinationAccountId;

  bool get isTransfer =>
      entryType.toLowerCase() == 'transfer' || flow.toLowerCase() == 'transfer';

  String get statusLabel {
    if (flow != 'Expense') return status;
    if (status == 'Posted') return 'Paga';
    if (status == 'Cancelled') return 'Cancelada';
    return transactionStatusForDate(flow, occurredAt, 'Posted') == 'Pending'
        ? 'Prevista'
        : 'Pendente';
  }

  factory TransactionSummary.fromJson(Map<String, dynamic> json) =>
      TransactionSummary(
        id: json['id'] as String,
        // Older pending records did not retain these values. They can still be
        // listed safely while the next sync reconciles the full server view.
        accountId: json['accountId'] as String? ?? '',
        categoryId: json['categoryId'] as String? ?? '',
        amount: json['amount'] as num,
        currency: json['currency'] as String,
        flow: json['flow'] as String,
        status: json['status'] as String,
        occurredAt: DateTime.parse(json['occurredAt'] as String).toLocal(),
        description: json['description'] as String,
        version: (json['version'] as num?)?.toInt() ?? 0,
        entryType: json['entryType'] as String? ?? 'Transaction',
        sourceAccountId: json['sourceAccountId'] as String?,
        destinationAccountId: json['destinationAccountId'] as String?,
      );
}

class FinanceRepository {
  FinanceRepository(this._auth, {Future<OfflineFinanceStore>? store})
    : _store = store ?? OfflineFinanceStore.open(_auth.session.subject);
  final AuthController _auth;
  final Future<OfflineFinanceStore> _store;

  late final Future<FinanceSyncService> _syncService = _store.then(
    (store) => FinanceSyncService(_auth, store),
  );

  // A target date is displayed back in the device time zone. Noon UTC keeps
  // its civil day stable in supported Brazilian time zones; UTC midnight would
  // render as the previous date there.
  static DateTime? _civilDateUtc(DateTime? value) => value == null
      ? null
      : DateTime.utc(value.year, value.month, value.day, 12);

  // Period boundaries are comparison instants, not display dates. They must
  // stay at UTC midnight so the first day of a month is fully included.
  static DateTime _periodBoundaryUtc(DateTime value) =>
      DateTime.utc(value.year, value.month, value.day);

  Future<List<TenantSummary>> tenants() async {
    try {
      final data = await _auth.getAuthenticated('/api/v1/tenants');
      if (data is! List) {
        throw const ApiException(
          ApiFailure.unexpected,
          'Não foi possível carregar os espaços financeiros.',
        );
      }
      final resources = data.cast<Map<String, dynamic>>();
      await (await _store).cacheAll('_identity', 'tenant', resources);
      return resources.map(TenantSummary.fromJson).toList(growable: false);
    } on ApiException catch (error) {
      if (!_canReadOffline(error)) rethrow;
      final cached = await (await _store).cached('_identity', 'tenant');
      if (cached.isEmpty) rethrow;
      return cached.map(TenantSummary.fromJson).toList(growable: false);
    }
  }

  Future<List<DashboardMetric>> dashboard(String tenantId, DateTime now) async {
    final from = DateTime(now.year, now.month);
    final to = DateTime(now.year, now.month + 1);
    final today = DateTime.now();
    final cacheKey = now.year == today.year && now.month == today.month
        ? 'dashboard'
        : 'dashboard-${now.year}-${now.month}';
    try {
      final data = await _auth.getAuthenticated(
        '/api/v1/dashboard',
        tenantId: tenantId,
        queryParameters: {
          'from': from.toUtc().toIso8601String(),
          'to': to.toUtc().toIso8601String(),
        },
      );
      final metrics = (data as Map<String, dynamic>)['metrics'] as List;
      final resources = metrics
          .cast<Map<String, dynamic>>()
          .map((item) => {...item, 'id': item['currency']})
          .toList(growable: false);
      await (await _store).cacheAll(tenantId, cacheKey, resources);
      return resources.map(DashboardMetric.fromJson).toList(growable: false);
    } on ApiException catch (error) {
      if (!_canReadOffline(error)) rethrow;
      return (await (await _store).cached(
        tenantId,
        cacheKey,
      )).map(DashboardMetric.fromJson).toList(growable: false);
    }
  }

  Future<ProfileSummary> profile(String tenantId) async {
    try {
      final data = await _auth.getAuthenticated(
        '/api/v1/profile',
        tenantId: tenantId,
      );
      if (data is! Map<String, dynamic>) {
        throw const ApiException(
          ApiFailure.unexpected,
          'Não foi possível carregar seu perfil.',
        );
      }
      await (await _store).cacheOne(tenantId, 'profile', data);
      return ProfileSummary.fromJson(data);
    } on ApiException catch (error) {
      if (!_canReadOffline(error)) rethrow;
      final cached = await (await _store).cached(tenantId, 'profile');
      if (cached.isEmpty) rethrow;
      return ProfileSummary.fromJson(cached.first);
    }
  }

  Future<List<AccountSummary>> accounts(String tenantId) async {
    try {
      final data = await _auth.getAuthenticated(
        '/api/v1/accounts',
        tenantId: tenantId,
        queryParameters: const {'page': '1', 'pageSize': '50'},
      );
      final resources = ((data as Map<String, dynamic>)['items'] as List)
          .cast<Map<String, dynamic>>();
      final store = await _store;
      final cached = await store.cached(tenantId, 'account');

      // Accounts back financial history. Do not erase usable local accounts
      // merely because a remote read unexpectedly comes back empty.
      if (resources.isEmpty && cached.isNotEmpty) {
        return cached.map(AccountSummary.fromJson).toList(growable: false);
      }

      await store.cacheAll(tenantId, 'account', resources);
      return resources.map(AccountSummary.fromJson).toList(growable: false);
    } on ApiException catch (error) {
      if (!_canReadOffline(error)) rethrow;
      return (await (await _store).cached(
        tenantId,
        'account',
      )).map(AccountSummary.fromJson).toList(growable: false);
    }
  }

  Future<List<CreditCardSummary>> creditCards(String tenantId) => _loadPage(
    tenantId: tenantId,
    endpoint: '/api/v1/credit-cards',
    entityType: 'card',
    parser: CreditCardSummary.fromJson,
    pageSize: '100',
  );

  Future<List<CreditCardInvoiceSummary>> creditCardInvoices({
    required String tenantId,
    required String cardId,
  }) =>
      _loadPage(
        tenantId: tenantId,
        endpoint: '/api/v1/credit-cards/$cardId/invoices',
        entityType: 'cardInvoice',
        parser: CreditCardInvoiceSummary.fromJson,
        pageSize: '100',
      ).then(
        (items) => items
            .where((invoice) => invoice.cardId == cardId)
            .toList(growable: false),
      );

  Future<List<TransactionSummary>> transactions(String tenantId) async {
    try {
      final maps = await _loadAllTransactionPages(tenantId);
      final store = await _store;
      final cached = await store.cached(tenantId, 'transaction');

      // Transactions are append-only financial history. A successful empty
      // response cannot safely replace a nonempty local ledger; it may be a
      // stale tenant context or a transient server-side read regression.
      if (maps.isEmpty && cached.isNotEmpty) {
        return cached.map(TransactionSummary.fromJson).toList(growable: false);
      }

      await store.cacheAll(tenantId, 'transaction', maps);
      return (await store.cached(
        tenantId,
        'transaction',
      )).map(TransactionSummary.fromJson).toList(growable: false);
    } on ApiException catch (error) {
      if (!_canReadOffline(error)) rethrow;
      return (await (await _store).cached(
        tenantId,
        'transaction',
      )).map(TransactionSummary.fromJson).toList(growable: false);
    }
  }

  Future<String> askFinancialAssistant({
    required String tenantId,
    required String question,
    required String period,
  }) async {
    final data = await _auth.postAuthenticated('/api/v1/ai/ask', {
      'question': question,
      'period': period,
    }, tenantId: tenantId);
    if (data is! Map<String, dynamic> || data['text'] is! String) {
      throw const ApiException(
        ApiFailure.unexpected,
        'O assistente retornou uma resposta inválida.',
      );
    }
    return data['text'] as String;
  }

  Future<List<CategorySummary>> categories(String tenantId) async {
    return _loadPage(
      tenantId: tenantId,
      endpoint: '/api/v1/categories',
      entityType: 'category',
      parser: CategorySummary.fromJson,
      pageSize: '100',
    );
  }

  Future<List<GoalSummary>> goals(String tenantId) => _loadPage(
    tenantId: tenantId,
    endpoint: '/api/v1/goals',
    entityType: 'goal',
    parser: GoalSummary.fromJson,
    pageSize: '100',
  );

  Future<PayYourselfFirstPlanSummary?> payYourselfFirstPlan(
    String tenantId, {
    bool allowCachedFallback = true,
  }) async {
    try {
      final data = await _auth.getAuthenticated(
        '/api/v1/investments/pay-yourself-first',
        tenantId: tenantId,
      );
      if (data == null) return null;
      if (data is! Map<String, dynamic>) {
        throw const ApiException(
          ApiFailure.unexpected,
          'Não foi possível carregar o planejamento de reserva.',
        );
      }
      await (await _store).cacheOne(tenantId, 'payYourselfFirstPlan', data);
      return PayYourselfFirstPlanSummary.fromJson(data);
    } on ApiException catch (error) {
      // A cached plan is suitable for a read-only simulation, but never for
      // an optimistic-concurrency token immediately before a write.
      if (!allowCachedFallback || !_canReadOffline(error)) rethrow;
      final cached = await (await _store).cached(
        tenantId,
        'payYourselfFirstPlan',
      );
      return cached.isEmpty
          ? null
          : PayYourselfFirstPlanSummary.fromJson(cached.first);
    }
  }

  Future<FinanceWriteState> configurePayYourselfFirstPlan({
    required String tenantId,
    PayYourselfFirstPlanSummary? existing,
    required num currentRate,
    num? goalRate,
    required DateTime effectiveFrom,
  }) {
    final operationId = _newOperationId();
    final localId = existing?.id ?? 'local-$operationId';
    // The API contract uses .NET DateOnly. Preserve the civil date selected
    // by the user; sending an ISO timestamp makes model binding reject it.
    final effectiveDay =
        '${effectiveFrom.year.toString().padLeft(4, '0')}-'
        '${effectiveFrom.month.toString().padLeft(2, '0')}-'
        '${effectiveFrom.day.toString().padLeft(2, '0')}';
    if (kDebugMode) {
      debugPrint(
        'RASS_PYP_SAVE_REQUEST: existing=${existing != null} '
        'version=${existing?.version} effectiveDay=$effectiveDay',
      );
    }
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/investments/pay-yourself-first',
      entityType: 'payYourselfFirstPlan',
      entityId: localId,
      payload: {
        'operationId': operationId,
        'version': existing?.version,
        'currentRate': currentRate,
        'goalRate': goalRate,
        'effectiveFrom': effectiveDay,
      },
      localResource: {
        'id': localId,
        'currentRate': currentRate,
        'goalRate': goalRate,
        'effectiveFrom': effectiveDay,
        'version': existing == null ? 0 : existing.version + 1,
      },
    );
  }

  Future<List<TargetPortfolioAllocationSummary>> targetPortfolio(
    String tenantId,
  ) async {
    const entityType = 'targetPortfolioAllocation';
    try {
      final data = await _auth.getAuthenticated(
        '/api/v1/investments/target-portfolio',
        tenantId: tenantId,
      );
      if (data is! List) {
        throw const ApiException(
          ApiFailure.unexpected,
          'Não foi possível carregar a distribuição planejada.',
        );
      }
      final resources = data
          .map((item) => Map<String, dynamic>.from(item as Map))
          .toList(growable: false);
      await (await _store).cacheAll(tenantId, entityType, resources);
      return (await (await _store).cached(
        tenantId,
        entityType,
      )).map(TargetPortfolioAllocationSummary.fromJson).toList(growable: false);
    } on ApiException catch (error) {
      if (!_canReadOffline(error)) rethrow;
      return (await (await _store).cached(
        tenantId,
        entityType,
      )).map(TargetPortfolioAllocationSummary.fromJson).toList(growable: false);
    }
  }

  /// Writes the whole target portfolio as one idempotent command.  Offline
  /// changes remain as a single pending command, so a reconnect cannot create
  /// duplicate allocations.
  Future<FinanceWriteState> setTargetPortfolio({
    required String tenantId,
    required List<TargetPortfolioAllocationSummary> allocations,
  }) async {
    const entityType = 'targetPortfolioAllocation';
    const entityId = 'target-portfolio';
    final total = allocations.fold<num>(0, (sum, item) => sum + item.weight);
    if (allocations.isEmpty || (total - 100).abs() > .001) {
      throw const ApiException(
        ApiFailure.validation,
        'A distribuição precisa totalizar 100%.',
      );
    }
    if (allocations.any((item) => item.weight < 0 || item.key.trim().isEmpty)) {
      throw const ApiException(
        ApiFailure.validation,
        'Informe percentuais válidos para a distribuição.',
      );
    }

    final store = await _store;
    final pending = await store.pending(tenantId);
    if (pending.any(
      (operation) =>
          operation.entityType == entityType && operation.entityId == entityId,
    )) {
      throw const ApiException(
        ApiFailure.validation,
        'A distribuição anterior ainda aguarda sincronização.',
      );
    }

    final operationId = _newOperationId();
    final payload = <String, dynamic>{
      'operationId': operationId,
      'allocations': allocations.map((item) => item.toRequestJson()).toList(),
    };
    try {
      await _auth.putAuthenticated(
        '/api/v1/investments/target-portfolio',
        payload,
        tenantId: tenantId,
      );
      return FinanceWriteState.applied;
    } on ApiException catch (error) {
      if (!_canQueueOffline(error)) rethrow;
      await store.enqueue(
        tenantId: tenantId,
        endpoint: '/api/v1/investments/target-portfolio',
        payload: payload,
        entityType: entityType,
        entityId: entityId,
        operationType: 'put',
      );
      final localResources = allocations
          .map(
            (item) => <String, dynamic>{
              'id': item.isPendingLocal
                  ? item.id
                  : 'local-$operationId-${item.key}',
              'investmentAssetId': item.investmentAssetId,
              'key': item.key,
              'assetClass': item.assetClass,
              'weight': item.weight,
              'version': 0,
            },
          )
          .toList(growable: false);
      await store.cacheAll(tenantId, entityType, localResources);
      return FinanceWriteState.pending;
    }
  }

  Future<List<ExpenseReductionGoalSummary>> expenseReductionGoals(
    String tenantId,
  ) => _loadPage(
    tenantId: tenantId,
    endpoint: '/api/v1/expense-reduction-goals',
    entityType: 'expenseReductionGoal',
    parser: ExpenseReductionGoalSummary.fromJson,
    pageSize: '100',
  );
  Future<List<ExpenseReductionOpportunitySummary>>
  expenseReductionOpportunities(
    String tenantId, {
    int months = 3,
    String? from,
    String? to,
  }) => _auth
      .getAuthenticated(
        '/api/v1/expense-reduction-opportunities',
        tenantId: tenantId,
        queryParameters: {
          if (from == null && to == null) 'months': '$months',
          'from': ?from,
          'to': ?to,
        },
      )
      .then((data) {
        if (data is! List) {
          throw const ApiException(
            ApiFailure.unexpected,
            'Resposta de oportunidades em formato inesperado.',
          );
        }
        try {
          return data
              .cast<Map<String, dynamic>>()
              .map(ExpenseReductionOpportunitySummary.fromJson)
              .toList(growable: false);
        } on TypeError {
          throw const ApiException(
            ApiFailure.unexpected,
            'Resposta de oportunidades em formato inesperado.',
          );
        }
      });
  Future<List<FinancialNotificationSummary>> notifications(String tenantId) =>
      _loadPage(
        tenantId: tenantId,
        endpoint: '/api/v1/notifications',
        entityType: 'notification',
        parser: FinancialNotificationSummary.fromJson,
        pageSize: '100',
        requireCachedDataOnFailure: true,
      );
  Future<void> markNotificationRead({
    required String tenantId,
    required FinancialNotificationSummary notification,
  }) async {
    if (notification.isRead) return;
    await _auth.postAuthenticated(
      '/api/v1/notifications/${notification.id}/read',
      {'operationId': _newOperationId(), 'version': notification.version},
      tenantId: tenantId,
    );
  }

  Future<FinanceWriteState> createExpenseReductionGoal({
    required String tenantId,
    String? categoryId,
    required num referenceAmount,
    required num targetAmount,
    required String currency,
    required DateTime periodStart,
    required DateTime periodEnd,
  }) async {
    final operationId = _newOperationId();
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/expense-reduction-goals',
      entityType: 'expenseReductionGoal',
      entityId: 'local-$operationId',
      payload: {
        'operationId': operationId,
        'categoryId': categoryId,
        'referenceAmount': referenceAmount,
        'targetAmount': targetAmount,
        'currency': currency,
        'periodStart': _periodBoundaryUtc(periodStart).toIso8601String(),
        'periodEnd': _periodBoundaryUtc(periodEnd).toIso8601String(),
      },
      localResource: {
        'id': 'local-$operationId',
        'categoryId': categoryId,
        'referenceAmount': referenceAmount,
        'targetAmount': targetAmount,
        'actualExpense': 0,
        'currency': currency,
        'periodStart': _periodBoundaryUtc(periodStart).toIso8601String(),
        'periodEnd': _periodBoundaryUtc(periodEnd).toIso8601String(),
        'version': 0,
        'isArchived': false,
      },
    );
  }

  Future<FinanceWriteState> createAccount({
    required String tenantId,
    required String name,
    required String currency,
    required num openingBalance,
    num overdraftLimit = 0,
    String accountType = 'Bank',
    String? subtype,
    String? institution,
    bool includeInNetWorth = true,
  }) async {
    final operationId = _newOperationId();
    final result = await _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/accounts',
      entityType: 'account',
      entityId: 'local-$operationId',
      payload: {
        'operationId': operationId,
        'name': name,
        'currency': currency,
        'openingBalance': openingBalance,
        'overdraftLimit': overdraftLimit,
        'accountType': accountType,
        'subtype': subtype,
        'institution': institution,
        'includeInNetWorth': includeInNetWorth,
      },
      localResource: {
        'id': 'local-$operationId',
        'name': name,
        'currency': currency,
        'balance': openingBalance,
        'overdraftLimit': overdraftLimit,
        'accountType': accountType,
        'subtype': subtype,
        'institution': institution,
        'includeInNetWorth': includeInNetWorth,
        'version': 0,
        'isArchived': false,
      },
    );
    if (result == FinanceWriteState.pending) {
      await _applyPendingDashboard(
        tenantId,
        currency,
        netWorthDelta: includeInNetWorth ? openingBalance : 0,
      );
    }
    return result;
  }

  Future<FinanceWriteState> createCategory({
    required String tenantId,
    required String name,
    required String flow,
  }) {
    final operationId = _newOperationId();
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/categories',
      entityType: 'category',
      entityId: 'local-$operationId',
      payload: {'operationId': operationId, 'name': name, 'flow': flow},
      localResource: {
        'id': 'local-$operationId',
        'name': name,
        'flow': flow,
        'isArchived': false,
      },
    );
  }

  Future<void> maintainAccount({
    required String tenantId,
    required AccountSummary account,
    required String name,
    bool archive = false,
  }) => _auth.patchAuthenticated('/api/v1/accounts/${account.id}', {
    'operationId': _newOperationId(),
    'version': account.version,
    'name': name,
    'archive': archive,
  }, tenantId: tenantId);

  Future<void> updateAccount({
    required String tenantId,
    required AccountSummary account,
    required String name,
    required num overdraftLimit,
    required String accountType,
    required String? subtype,
    required String? institution,
    required bool includeInNetWorth,
  }) => _auth.putAuthenticated('/api/v1/accounts/${account.id}', {
    'operationId': _newOperationId(),
    'version': account.version,
    'name': name,
    'overdraftLimit': overdraftLimit,
    'accountType': accountType,
    'subtype': subtype,
    'institution': institution,
    'includeInNetWorth': includeInNetWorth,
  }, tenantId: tenantId);

  Future<void> maintainCategory({
    required String tenantId,
    required CategorySummary category,
    required String name,
    bool archive = false,
  }) => _auth.patchAuthenticated('/api/v1/categories/${category.id}', {
    'operationId': _newOperationId(),
    'version': category.version,
    'name': name,
    'archive': archive,
  }, tenantId: tenantId);

  Future<FinanceWriteState> createGoal({
    required String tenantId,
    required String name,
    required num targetAmount,
    required String currency,
    DateTime? targetDate,
  }) {
    final operationId = _newOperationId();
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/goals',
      entityType: 'goal',
      entityId: 'local-$operationId',
      payload: {
        'operationId': operationId,
        'name': name,
        'targetAmount': targetAmount,
        'currency': currency,
        'targetDate': _civilDateUtc(targetDate)?.toIso8601String(),
      },
      localResource: {
        'id': 'local-$operationId',
        'name': name,
        'targetAmount': targetAmount,
        'currentAmount': 0,
        'currency': currency,
        'targetDate': _civilDateUtc(targetDate)?.toIso8601String(),
        'status': 'Active',
        'version': 0,
      },
    );
  }

  Future<FinanceWriteState> updateGoal({
    required String tenantId,
    required GoalSummary goal,
    required String name,
    required num targetAmount,
    DateTime? targetDate,
  }) => _writeOrQueue(
    tenantId: tenantId,
    endpoint: '/api/v1/goals/${goal.id}',
    entityType: 'goal',
    entityId: goal.id,
    operationType: 'put',
    payload: {
      'operationId': _newOperationId(),
      'version': goal.version,
      'name': name,
      'targetAmount': targetAmount,
      'currency': goal.currency,
      'targetDate': _civilDateUtc(targetDate)?.toIso8601String(),
    },
    request: (payload) => _auth.putAuthenticated(
      '/api/v1/goals/${goal.id}',
      payload,
      tenantId: tenantId,
    ),
  );

  Future<FinanceWriteState> addGoalProgress({
    required String tenantId,
    required GoalSummary goal,
    required num amount,
  }) async {
    final operationId = _newOperationId();
    final result = await _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/goals/${goal.id}/progress',
      entityType: 'goal',
      entityId: goal.id,
      payload: {
        'operationId': operationId,
        'version': goal.version,
        'amount': amount,
        'currency': goal.currency,
      },
    );
    if (result == FinanceWriteState.pending) {
      final store = await _store;
      await store.cacheOne(tenantId, 'goal', {
        'id': goal.id,
        'name': goal.name,
        'targetAmount': goal.targetAmount,
        'currentAmount': (goal.currentAmount + amount).clamp(
          0,
          goal.targetAmount,
        ),
        'currency': goal.currency,
        'targetDate': goal.targetDate?.toUtc().toIso8601String(),
        'status': goal.currentAmount + amount >= goal.targetAmount
            ? 'Completed'
            : goal.status,
        'version': goal.version + 1,
      });
    }
    return result;
  }

  Future<FinanceWriteState> archiveGoal({
    required String tenantId,
    required GoalSummary goal,
    bool archive = true,
  }) {
    final operationId = _newOperationId();
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/goals/${goal.id}/archive',
      entityType: 'goal',
      entityId: goal.id,
      payload: {
        'operationId': operationId,
        'version': goal.version,
        'archive': archive,
      },
    );
  }

  Future<FinanceWriteState> archiveExpenseReductionGoal({
    required String tenantId,
    required ExpenseReductionGoalSummary goal,
    bool archive = true,
  }) {
    final operationId = _newOperationId();
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/expense-reduction-goals/${goal.id}/archive',
      entityType: 'expenseReductionGoal',
      entityId: goal.id,
      payload: {
        'operationId': operationId,
        'version': goal.version,
        'archive': archive,
      },
    );
  }

  Future<FinanceWriteState> createCreditCard({
    required String tenantId,
    required String name,
    required num limit,
    required int closingDay,
    required int dueDay,
    required String institution,
    String? brand,
    String? preferredPaymentAccountId,
    String? accentColor,
  }) {
    final operationId = _newOperationId();
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/credit-cards',
      entityType: 'card',
      entityId: 'local-$operationId',
      payload: {
        'operationId': operationId,
        'name': name,
        'currency': 'BRL',
        'limit': limit,
        'closingDay': closingDay,
        'dueDay': dueDay,
        'institution': institution,
        'brand': brand,
        'preferredPaymentAccountId': preferredPaymentAccountId,
        'accentColor': accentColor,
      },
      localResource: {
        'id': 'local-$operationId',
        'name': name,
        'currency': 'BRL',
        'limit': limit,
        'outstanding': 0,
        'closingDay': closingDay,
        'dueDay': dueDay,
        'institution': institution,
        'brand': brand,
        'preferredPaymentAccountId': preferredPaymentAccountId,
        'accentColor': accentColor,
        'version': 0,
        'isArchived': false,
      },
    );
  }

  Future<FinanceWriteState> maintainCreditCard({
    required String tenantId,
    required CreditCardSummary card,
    required bool archive,
  }) {
    final operationId = _newOperationId();
    return _writeOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/credit-cards/${card.id}',
      entityType: 'card',
      entityId: card.id,
      operationType: 'maintain',
      payload: {
        'operationId': operationId,
        'version': card.version,
        'name': card.name,
        'archive': archive,
      },
      request: (payload) => _auth.patchAuthenticated(
        '/api/v1/credit-cards/${card.id}',
        payload,
        tenantId: tenantId,
      ),
    );
  }

  Future<FinanceWriteState> createCreditCardPurchase({
    required String tenantId,
    required CreditCardSummary card,
    required CategorySummary category,
    required num amount,
    required String description,
    required int installmentCount,
    DateTime? occurredAt,
  }) {
    if (card.id.startsWith('local-') || card.version <= 0) {
      throw const ApiException(
        ApiFailure.validation,
        'Cartão ainda não sincronizado. Sincronize e atualize a lista antes de registrar uma compra.',
      );
    }
    final operationId = _newOperationId();
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/credit-card-purchases',
      entityType: 'cardPurchase',
      entityId: 'local-$operationId',
      payload: {
        'operationId': operationId,
        'cardId': card.id,
        'cardVersion': card.version,
        'categoryId': category.id,
        'amount': amount,
        'currency': card.currency,
        'occurredAt': _financialDayToUtc(
          occurredAt ?? DateTime.now(),
        ).toIso8601String(),
        'description': description,
        'installmentCount': installmentCount,
      },
      localResource: {
        'id': 'local-$operationId',
        'cardId': card.id,
        'categoryId': category.id,
        'amount': amount,
        'currency': card.currency,
        'description': description,
        'installmentCount': installmentCount,
        'occurredAt': _financialDayToUtc(
          occurredAt ?? DateTime.now(),
        ).toIso8601String(),
        'version': 0,
      },
    );
  }

  Future<FinanceWriteState> payCreditCardInvoice({
    required String tenantId,
    required CreditCardInvoiceSummary invoice,
    required AccountSummary account,
    required num amount,
    DateTime? occurredAt,
  }) {
    final operationId = _newOperationId();
    return _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/credit-card-invoices/${invoice.id}/payments',
      entityType: 'cardInvoice',
      entityId: invoice.id,
      payload: {
        'operationId': operationId,
        'invoiceVersion': invoice.version,
        'accountId': account.id,
        'accountVersion': account.version,
        'amount': amount,
        'currency': invoice.currency,
        'occurredAt': _financialDayToUtc(
          occurredAt ?? DateTime.now(),
        ).toIso8601String(),
        'description': 'Pagamento de fatura',
      },
    );
  }

  Future<FinanceWriteState> createTransaction({
    required String tenantId,
    required AccountSummary account,
    required CategorySummary category,
    required num amount,
    required String description,
    required DateTime occurredAt,
    String status = 'Posted',
  }) async {
    final transactionStatus = transactionStatusForDate(
      category.flow,
      occurredAt,
      status,
    );
    final operationId = _newOperationId();
    final occurredAtValue = _financialDayToUtc(occurredAt);
    final occurredAtJson = occurredAtValue.toIso8601String();
    final result = await _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/transactions',
      entityType: 'transaction',
      entityId: 'local-$operationId',
      payload: {
        'operationId': operationId,
        'accountId': account.id,
        'categoryId': category.id,
        'amount': amount,
        'currency': account.currency,
        'flow': category.flow,
        'status': transactionStatus,
        'occurredAt': occurredAtJson,
        'description': description,
        'accountVersion': account.version,
      },
      localResource: {
        'id': 'local-$operationId',
        'accountId': account.id,
        'categoryId': category.id,
        'amount': amount,
        'currency': account.currency,
        'flow': category.flow,
        'status': transactionStatus,
        'occurredAt': occurredAtJson,
        'description': description,
        'version': 0,
      },
    );
    if (result == FinanceWriteState.pending && transactionStatus == 'Posted') {
      final income = category.flow == 'Income' ? amount : 0;
      final expense = category.flow == 'Expense' ? amount : 0;
      await _adjustCachedAccount(
        tenantId,
        account,
        category.flow == 'Income' ? amount : -amount,
      );
      await _applyPendingDashboard(
        tenantId,
        account.currency,
        netWorthDelta: income - expense,
        incomeDelta: income,
        expenseDelta: expense,
      );
    }
    return result;
  }

  Future<FinanceWriteState> createTransfer({
    required String tenantId,
    required AccountSummary source,
    required AccountSummary destination,
    required num amount,
    required String description,
    required DateTime occurredAt,
  }) async {
    final operationId = _newOperationId();
    final occurredAtValue = _financialDayToUtc(occurredAt);
    final occurredAtJson = occurredAtValue.toIso8601String();
    final result = await _postOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/transfers',
      entityType: 'transfer',
      entityId: 'local-$operationId',
      payload: {
        'operationId': operationId,
        'sourceAccountId': source.id,
        'destinationAccountId': destination.id,
        'amount': amount,
        'currency': source.currency,
        'occurredAt': occurredAtJson,
        'description': description,
        'sourceVersion': source.version,
        'destinationVersion': destination.version,
      },
    );
    if (result == FinanceWriteState.pending) {
      await _adjustCachedAccount(tenantId, source, -amount);
      await _adjustCachedAccount(tenantId, destination, amount);
      await (await _store).cacheOne(tenantId, 'transaction', {
        'id': 'local-$operationId',
        'accountId': source.id,
        'categoryId': '',
        'sourceAccountId': source.id,
        'destinationAccountId': destination.id,
        'entryType': 'Transfer',
        'amount': amount,
        'currency': source.currency,
        'flow': 'Transfer',
        'status': 'Posted',
        'occurredAt': occurredAtJson,
        'description': description,
        'version': 0,
      });
    }
    return result;
  }

  Future<FinanceWriteState> cancelTransaction({
    required String tenantId,
    required TransactionSummary transaction,
    required AccountSummary account,
  }) async {
    final operationId = _newOperationId();
    final result = await _writeOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/transactions/${transaction.id}/cancel',
      entityType: 'transaction',
      entityId: transaction.id,
      operationType: 'cancel',
      payload: {
        'operationId': operationId,
        'version': transaction.version,
        'accountVersion': account.version,
      },
      request: (payload) => _auth.postAuthenticated(
        '/api/v1/transactions/${transaction.id}/cancel',
        payload,
        tenantId: tenantId,
      ),
    );
    if (result == FinanceWriteState.pending) {
      await _cacheTransactionChange(tenantId, transaction, {
        'status': 'Cancelled',
      });
      if (transaction.status != 'Posted') return result;
      final delta = transaction.flow == 'Income'
          ? -transaction.amount
          : transaction.amount;
      await _adjustCachedAccount(tenantId, account, delta);
      await _applyPendingDashboard(
        tenantId,
        transaction.currency,
        netWorthDelta: delta,
        incomeDelta: transaction.flow == 'Income' ? -transaction.amount : 0,
        expenseDelta: transaction.flow == 'Expense' ? -transaction.amount : 0,
      );
    }
    return result;
  }

  Future<FinanceWriteState> editTransaction({
    required String tenantId,
    required TransactionSummary transaction,
    required AccountSummary account,
    required num amount,
    required String description,
    required DateTime occurredAt,
    String? status,
  }) async {
    final transactionStatus = transactionStatusForEdit(
      transaction,
      occurredAt,
      status,
    );
    final operationId = _newOperationId();
    final result = await _writeOrQueue(
      tenantId: tenantId,
      endpoint: '/api/v1/transactions/${transaction.id}',
      entityType: 'transaction',
      entityId: transaction.id,
      operationType: 'put',
      payload: {
        'operationId': operationId,
        'version': transaction.version,
        'categoryId': transaction.categoryId,
        'amount': amount,
        'currency': transaction.currency,
        'status': transactionStatus,
        'occurredAt': _financialDayToUtc(occurredAt).toIso8601String(),
        'description': description,
        'accountVersion': account.version,
      },
      request: (payload) => _auth.putAuthenticated(
        '/api/v1/transactions/${transaction.id}',
        payload,
        tenantId: tenantId,
      ),
    );
    if (result == FinanceWriteState.pending) {
      await _cacheTransactionChange(tenantId, transaction, {
        'amount': amount,
        'status': transactionStatus,
        'description': description,
        'occurredAt': _financialDayToUtc(occurredAt).toIso8601String(),
      });
      final difference =
          (transactionStatus == 'Posted' ? amount : 0) -
          (transaction.status == 'Posted' ? transaction.amount : 0);
      if (difference != 0) {
        final balanceDelta = transaction.flow == 'Income'
            ? difference
            : -difference;
        await _adjustCachedAccount(tenantId, account, balanceDelta);
        await _applyPendingDashboard(
          tenantId,
          transaction.currency,
          netWorthDelta: balanceDelta,
          incomeDelta: transaction.flow == 'Income' ? difference : 0,
          expenseDelta: transaction.flow == 'Expense' ? difference : 0,
        );
      }
    }
    return result;
  }

  Future<FinanceSyncResult> synchronize(String tenantId) async =>
      (await _syncService).synchronize(tenantId);

  Future<int> pendingSyncCount(String tenantId) async =>
      (await _store).pendingCount(tenantId);

  Future<List<SyncConflict>> syncConflicts(String tenantId) async =>
      (await _store).conflicts(tenantId);

  Future<void> discardSyncConflict(String tenantId, String operationId) async =>
      (await _store).discardConflict(tenantId, operationId);

  Future<void> dispose() async => (await _store).close();

  Future<List<T>> _loadPage<T>({
    required String tenantId,
    required String endpoint,
    required String entityType,
    required T Function(Map<String, dynamic>) parser,
    String pageSize = '50',
    bool requireCachedDataOnFailure = false,
  }) async {
    try {
      final data = await _auth.getAuthenticated(
        endpoint,
        tenantId: tenantId,
        queryParameters: {'page': '1', 'pageSize': pageSize},
      );

      final resources = ((data as Map<String, dynamic>)['items'] as List)
          .cast<Map<String, dynamic>>();
      if (kDebugMode && entityType == 'card') {
        for (final resource in resources) {
          debugPrint(
            'CHECKPOINT12_CARD_API: '
            'id=${resource['id']}, '
            'version=${resource['version']}, '
            'hasVersion=${resource.containsKey('version')}',
          );
        }
      }
      await (await _store).cacheAll(tenantId, entityType, resources);
      return resources.map(parser).toList(growable: false);
    } on ApiException catch (error) {
      if (!_canReadOffline(error)) rethrow;
      final cachedResources = await (await _store).cached(tenantId, entityType);
      if (requireCachedDataOnFailure && cachedResources.isEmpty) rethrow;
      if (kDebugMode && entityType == 'card') {
        for (final resource in cachedResources) {
          debugPrint(
            'CHECKPOINT12_CARD_CACHE: '
            'id=${resource['id']}, '
            'version=${resource['version']}, '
            'hasVersion=${resource.containsKey('version')}',
          );
        }
      }
      return cachedResources.map(parser).toList(growable: false);
    }
  }

  Future<List<Map<String, dynamic>>> _loadAllTransactionPages(
    String tenantId,
  ) async {
    const pageSize = 100;
    final resources = <Map<String, dynamic>>[];
    for (var pageNumber = 1; pageNumber <= 1000; pageNumber++) {
      final data = await _auth.getAuthenticated(
        '/api/v1/transactions',
        tenantId: tenantId,
        queryParameters: {'page': '$pageNumber', 'pageSize': '$pageSize'},
      );
      if (data is! Map<String, dynamic> || data['page'] is! Map) {
        throw const ApiException(
          ApiFailure.unexpected,
          'Não foi possível carregar as transações.',
        );
      }
      final page = Map<String, dynamic>.from(data['page'] as Map);
      final items = page['items'];
      final total = page['total'];
      if (items is! List || total is! num || total < 0) {
        throw const ApiException(
          ApiFailure.unexpected,
          'Não foi possível carregar as transações.',
        );
      }
      resources.addAll(
        items.map((item) => Map<String, dynamic>.from(item as Map)),
      );
      if (resources.length >= total) return resources;
      if (items.isEmpty) break;
    }
    throw const ApiException(
      ApiFailure.unexpected,
      'A paginação de transações é inválida.',
    );
  }

  Future<FinanceWriteState> _postOrQueue({
    required String tenantId,
    required String endpoint,
    required String entityType,
    required String entityId,
    required Map<String, dynamic> payload,
    Map<String, dynamic>? localResource,
  }) async {
    try {
      final response = await _auth.postAuthenticated(
        endpoint,
        payload,
        tenantId: tenantId,
      );
      if (localResource != null && response is Map) {
        final resourceId = response['resourceId'];
        if (resourceId is String && resourceId.isNotEmpty) {
          final version = response['version'];
          await (await _store).cacheOne(tenantId, entityType, {
            ...localResource,
            'id': resourceId,
            'version': version is num ? version.toInt() : 0,
          });
        }
      }
      return FinanceWriteState.applied;
    } on ApiException catch (error) {
      if (!_canQueueOffline(error)) rethrow;
      final store = await _store;
      await store.enqueue(
        tenantId: tenantId,
        endpoint: endpoint,
        payload: payload,
        entityType: entityType,
        entityId: entityId,
        operationType: 'create',
      );
      if (localResource != null) {
        await store.cacheOne(tenantId, entityType, localResource);
      }
      return FinanceWriteState.pending;
    }
  }

  Future<FinanceWriteState> _writeOrQueue({
    required String tenantId,
    required String endpoint,
    required String entityType,
    required String entityId,
    required String operationType,
    required Map<String, dynamic> payload,
    required Future<Object?> Function(Map<String, dynamic>) request,
  }) async {
    try {
      await request(payload);
      return FinanceWriteState.applied;
    } on ApiException catch (error) {
      if (!_canQueueOffline(error)) rethrow;
      await (await _store).enqueue(
        tenantId: tenantId,
        endpoint: endpoint,
        payload: payload,
        entityType: entityType,
        entityId: entityId,
        operationType: operationType,
      );
      return FinanceWriteState.pending;
    }
  }

  Future<void> _cacheTransactionChange(
    String tenantId,
    TransactionSummary transaction,
    Map<String, dynamic> changes,
  ) async {
    final store = await _store;
    final resources = await store.cached(tenantId, 'transaction');
    Map<String, dynamic>? resource;
    for (final item in resources) {
      if (item['id'] == transaction.id) {
        resource = item;
        break;
      }
    }
    if (resource == null) return;
    await store.cacheOne(tenantId, 'transaction', {
      ...resource,
      ...changes,
      'version': transaction.version + 1,
    });
  }

  bool _canReadOffline(ApiException error) =>
      error.failure == ApiFailure.offline ||
      error.failure == ApiFailure.timeout ||
      error.failure == ApiFailure.unavailable;

  bool _canQueueOffline(ApiException error) => _canReadOffline(error);

  Future<void> _adjustCachedAccount(
    String tenantId,
    AccountSummary account,
    num delta,
  ) async {
    final store = await _store;
    final resources = await store.cached(tenantId, 'account');
    final index = resources.indexWhere(
      (resource) => resource['id'] == account.id,
    );
    if (index < 0) return;
    final resource = {...resources[index]};
    resource['balance'] = (resource['balance'] as num) + delta;
    resource['version'] = (resource['version'] as num) + 1;
    await store.cacheOne(tenantId, 'account', resource);
  }

  Future<void> _applyPendingDashboard(
    String tenantId,
    String currency, {
    num netWorthDelta = 0,
    num incomeDelta = 0,
    num expenseDelta = 0,
  }) async {
    final store = await _store;
    final resources = await store.cached(tenantId, 'dashboard');
    final index = resources.indexWhere(
      (resource) => resource['currency'] == currency,
    );
    final resource = index < 0
        ? <String, dynamic>{
            'id': currency,
            'currency': currency,
            'netWorth': 0,
            'income': 0,
            'expense': 0,
            'savingsRate': 0,
            'budgetUsed': 0,
            'activeGoals': 0,
          }
        : {...resources[index]};
    resource['netWorth'] = (resource['netWorth'] as num) + netWorthDelta;
    resource['income'] = (resource['income'] as num) + incomeDelta;
    resource['expense'] = (resource['expense'] as num) + expenseDelta;
    final income = resource['income'] as num;
    final expense = resource['expense'] as num;
    resource['savingsRate'] = income == 0 ? 0 : (income - expense) / income;
    await store.cacheOne(tenantId, 'dashboard', resource);
  }
}

String _newOperationId() {
  final random = Random.secure();
  final bytes = List<int>.generate(16, (_) => random.nextInt(256));
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  final hex = bytes
      .map((value) => value.toRadixString(16).padLeft(2, '0'))
      .join();
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-${hex.substring(12, 16)}-${hex.substring(16, 20)}-${hex.substring(20)}';
}

/// Financial dates are civil days. Noon UTC avoids changing the selected date
/// when a record is rendered in the supported Brazilian local time zones.
DateTime _financialDayToUtc(DateTime value) =>
    DateTime.utc(value.year, value.month, value.day, 12);
