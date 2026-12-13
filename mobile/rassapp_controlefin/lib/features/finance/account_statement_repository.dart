part of 'finance_repository.dart';

class AccountStatement {
  const AccountStatement(this.data, {this.isCached = false, this.cachedAt});
  final Map<String, dynamic> data;
  final bool isCached;
  final DateTime? cachedAt;
  AccountSummary get account => AccountSummary.fromJson(
    Map<String, dynamic>.from(data['account'] as Map),
  );
  num get openingBalance => data['openingBalance'] as num;
  num get closingBalance => data['closingBalance'] as num;
  num get ledgerBalance => data['ledgerBalance'] as num;
  bool get isReconciled => data['isReconciled'] as bool;
  Map<String, dynamic> get totals =>
      Map<String, dynamic>.from(data['totals'] as Map);
  List<Map<String, dynamic>> get entries =>
      ((data['entries'] as Map)['items'] as List)
          .map((e) => Map<String, dynamic>.from(e as Map))
          .toList();
  int get total => ((data['entries'] as Map)['total'] as num).toInt();
  List<Map<String, dynamic>> get history => (data['history'] as List)
      .map((e) => Map<String, dynamic>.from(e as Map))
      .toList();
  List<TransactionSummary> get pending => (data['pending'] as List)
      .map(
        (e) => TransactionSummary.fromJson(Map<String, dynamic>.from(e as Map)),
      )
      .toList();
}

extension AccountStatementRepository on FinanceRepository {
  Future<AccountStatement> accountStatement({
    required String tenantId,
    required String accountId,
    required DateTime from,
    required DateTime to,
    String search = '',
    String? kind,
    int page = 1,
  }) async {
    final query = <String, String>{
      'from': from.toUtc().toIso8601String(),
      'to': to.toUtc().toIso8601String(),
      'page': '$page',
      'pageSize': '30',
      if (search.trim().isNotEmpty) 'search': search.trim(),
      'kind': ?kind,
    };
    final key = '$accountId:${Uri(queryParameters: query).query}';
    final store = await _store;
    try {
      final raw = await _auth.getAuthenticated(
        '/api/v1/accounts/$accountId/statement',
        tenantId: tenantId,
        queryParameters: query,
      );
      if (raw is! Map<String, dynamic> ||
          raw['account'] is! Map ||
          (raw['account'] as Map)['id'] != accountId ||
          raw['entries'] is! Map ||
          raw['totals'] is! Map ||
          raw['history'] is! List ||
          raw['pending'] is! List) {
        throw const ApiException(
          ApiFailure.unexpected,
          'Extrato recebido em formato inválido.',
        );
      }
      final now = DateTime.now().toUtc();
      await store.cacheOne(tenantId, 'account-statement', {
        'id': key,
        'version': (raw['account'] as Map)['version'] ?? 0,
        'cachedAt': now.toIso8601String(),
        'statement': raw,
      });
      return AccountStatement(raw, cachedAt: now);
    } on ApiException catch (error) {
      if (!_canReadOffline(error)) rethrow;
      final cached = await store.cached(tenantId, 'account-statement');
      for (final row in cached) {
        if (row['id'] == key) {
          return AccountStatement(
            Map<String, dynamic>.from(row['statement'] as Map),
            isCached: true,
            cachedAt: DateTime.tryParse(
              row['cachedAt'] as String? ?? '',
            )?.toLocal(),
          );
        }
      }
      rethrow;
    }
  }
}
