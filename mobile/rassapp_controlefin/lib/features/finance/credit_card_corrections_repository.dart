part of 'finance_repository.dart';

class CardInstallmentDetail {
  const CardInstallmentDetail(
    this.id,
    this.invoiceId,
    this.number,
    this.amount,
    this.competence,
    this.status,
  );
  final String id, invoiceId, status;
  final int number;
  final num amount;
  final DateTime competence;
  factory CardInstallmentDetail.fromJson(Map<String, dynamic> j) =>
      CardInstallmentDetail(
        j['id'] as String,
        j['invoiceId'] as String,
        (j['number'] as num).toInt(),
        j['amount'] as num,
        DateTime.parse(j['competence'] as String),
        j['status'] as String,
      );
}

class CardPurchaseDetail {
  const CardPurchaseDetail({
    required this.id,
    required this.cardId,
    required this.categoryId,
    required this.description,
    required this.amount,
    required this.currency,
    required this.purchasedOn,
    required this.installmentCount,
    required this.cancelled,
    required this.version,
    required this.installments,
  });
  final String id, cardId, categoryId, description, currency;
  final num amount;
  final DateTime purchasedOn;
  final int installmentCount, version;
  final bool cancelled;
  final List<CardInstallmentDetail> installments;
  factory CardPurchaseDetail.fromJson(Map<String, dynamic> j) =>
      CardPurchaseDetail(
        id: j['id'] as String,
        cardId: j['cardId'] as String,
        categoryId: j['categoryId'] as String,
        description: j['description'] as String,
        amount: j['amount'] as num,
        currency: j['currency'] as String,
        purchasedOn: DateTime.parse(j['purchasedOn'] as String),
        installmentCount: (j['installmentCount'] as num).toInt(),
        cancelled: j['isCancelled'] as bool,
        version: (j['version'] as num).toInt(),
        installments: (j['installments'] as List)
            .map(
              (x) => CardInstallmentDetail.fromJson(
                Map<String, dynamic>.from(x as Map),
              ),
            )
            .toList(),
      );
}

class CardAdjustmentDetail {
  const CardAdjustmentDetail({
    required this.id,
    required this.cardId,
    required this.invoiceId,
    required this.kind,
    required this.amount,
    required this.currency,
    required this.reason,
    required this.version,
    this.purchaseId,
    this.sourceInvoiceId,
    this.originalAdjustmentId,
  });
  final String id, cardId, invoiceId, kind, currency, reason;
  final String? purchaseId, sourceInvoiceId, originalAdjustmentId;
  final num amount;
  final int version;
  factory CardAdjustmentDetail.fromJson(Map<String, dynamic> j) =>
      CardAdjustmentDetail(
        id: j['id'] as String,
        cardId: j['cardId'] as String,
        invoiceId: j['invoiceId'] as String,
        kind: j['kind'] as String,
        amount: j['amount'] as num,
        currency: j['currency'] as String,
        reason: j['reason'] as String,
        version: (j['version'] as num).toInt(),
        purchaseId: j['purchaseId'] as String?,
        sourceInvoiceId: j['sourceInvoiceId'] as String?,
        originalAdjustmentId: j['originalAdjustmentId'] as String?,
      );
}

extension CreditCardCorrectionsRepository on FinanceRepository {
  String newCardCorrectionOperationId() => _newOperationId();
  Future<List<Map<String, dynamic>>> _allCardDetails(
    String tenantId,
    String endpoint,
  ) async {
    final result = <Map<String, dynamic>>[];
    for (var page = 1; page <= 1000; page++) {
      final value = await _auth.getAuthenticated(
        endpoint,
        tenantId: tenantId,
        queryParameters: {'page': '$page', 'pageSize': '100'},
      );
      if (value is! Map || value['items'] is! List || value['total'] is! num) {
        throw const ApiException(
          ApiFailure.unexpected,
          'Resposta de cartão inválida. Atualize antes de corrigir.',
        );
      }
      final rows = (value['items'] as List)
          .map((x) => Map<String, dynamic>.from(x as Map))
          .toList();
      result.addAll(rows);
      if (result.length >= (value['total'] as num)) return result;
      if (rows.isEmpty) break;
    }
    throw const ApiException(
      ApiFailure.unexpected,
      'Não foi possível carregar todo o histórico do cartão.',
    );
  }

  Future<List<CardPurchaseDetail>> cardPurchases(
    String tenantId,
    String cardId,
  ) async => (await _allCardDetails(
    tenantId,
    '/api/v1/credit-cards/$cardId/purchases',
  )).map(CardPurchaseDetail.fromJson).where((x) => x.cardId == cardId).toList();
  Future<List<CardAdjustmentDetail>> cardAdjustments(
    String tenantId,
    String cardId,
  ) async =>
      (await _allCardDetails(
            tenantId,
            '/api/v1/credit-cards/$cardId/adjustments',
          ))
          .map(CardAdjustmentDetail.fromJson)
          .where((x) => x.cardId == cardId)
          .toList();
  Future<List<CreditCardInvoiceSummary>> invoicesForCorrections(
    String tenantId,
    String cardId,
  ) async =>
      (await _allCardDetails(tenantId, '/api/v1/credit-cards/$cardId/invoices'))
          .map(CreditCardInvoiceSummary.fromJson)
          .where((x) => x.cardId == cardId)
          .toList();
  Future<void> reviseCardPurchase({
    required String tenantId,
    required String operationId,
    required CreditCardSummary card,
    required CardPurchaseDetail purchase,
    required String categoryId,
    required num amount,
    required String description,
    required DateTime purchasedOn,
    required String reason,
    CreditCardInvoiceSummary? adjustmentInvoice,
  }) async {
    await _auth
        .putAuthenticated('/api/v1/credit-card-purchases/${purchase.id}', {
          'operationId': operationId,
          'version': purchase.version,
          'cardVersion': card.version,
          'categoryId': categoryId,
          'amount': amount,
          'currency': card.currency,
          'occurredAt': _financialDayToUtc(purchasedOn).toIso8601String(),
          'description': description,
          'reason': reason,
          'adjustmentInvoiceId': adjustmentInvoice?.id,
          'adjustmentInvoiceVersion': adjustmentInvoice?.version,
        }, tenantId: tenantId);
  }

  Future<void> cancelCardPurchase({
    required String tenantId,
    required String operationId,
    required CreditCardSummary card,
    required CardPurchaseDetail purchase,
    required String reason,
    CreditCardInvoiceSummary? adjustmentInvoice,
  }) async {
    await _auth.postAuthenticated(
      '/api/v1/credit-card-purchases/${purchase.id}/cancel',
      {
        'operationId': operationId,
        'version': purchase.version,
        'cardVersion': card.version,
        'reason': reason,
        'adjustmentInvoiceId': adjustmentInvoice?.id,
        'adjustmentInvoiceVersion': adjustmentInvoice?.version,
      },
      tenantId: tenantId,
    );
  }

  Future<void> addCardCharge({
    required String tenantId,
    required String operationId,
    required CreditCardSummary card,
    required CreditCardInvoiceSummary invoice,
    required String kind,
    required num amount,
    required String reason,
  }) async {
    await _auth.postAuthenticated(
      '/api/v1/credit-card-invoices/${invoice.id}/charges',
      {
        'operationId': operationId,
        'invoiceVersion': invoice.version,
        'cardVersion': card.version,
        'kind': kind,
        'amount': amount,
        'currency': card.currency,
        'reason': reason,
      },
      tenantId: tenantId,
    );
  }

  Future<void> correctCardCharge({
    required String tenantId,
    required String operationId,
    required CreditCardSummary card,
    required CardAdjustmentDetail charge,
    required CreditCardInvoiceSummary invoice,
    required num correctedAmount,
    required String reason,
    CreditCardInvoiceSummary? adjustmentInvoice,
  }) async {
    await _auth.postAuthenticated(
      '/api/v1/credit-card-adjustments/${charge.id}/corrections',
      {
        'operationId': operationId,
        'invoiceVersion': invoice.version,
        'cardVersion': card.version,
        'correctedAmount': correctedAmount,
        'reason': reason,
        'adjustmentInvoiceId': adjustmentInvoice?.id,
        'adjustmentInvoiceVersion': adjustmentInvoice?.version,
      },
      tenantId: tenantId,
    );
  }
}
