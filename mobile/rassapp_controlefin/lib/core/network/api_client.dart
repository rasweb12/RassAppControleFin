import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart' show appFlavor;
import 'package:http/http.dart' as http;

import '../config/app_config.dart';

enum ApiFailure {
  validation,
  unauthorized,
  forbidden,
  notFound,
  conflict,
  ruleViolation,
  rateLimited,
  timeout,
  offline,
  unavailable,
  unexpected,
}

class ApiException implements Exception {
  const ApiException(
    this.failure,
    this.message, {
    this.statusCode,
    this.correlationId,
  });
  final ApiFailure failure;
  final String message;
  final int? statusCode;
  final String? correlationId;
}

class ApiClient {
  ApiClient({http.Client? client}) : _client = client ?? http.Client();
  final http.Client _client;

  Future<Map<String, dynamic>> post(
    String path,
    Map<String, dynamic> payload, {
    Map<String, String> headers = const {},
  }) async {
    final data = await postData(path, payload, headers: headers);
    if (data is Map<String, dynamic>) return data;
    throw const ApiException(
      ApiFailure.unexpected,
      'A resposta recebida não possui o formato esperado.',
    );
  }

  Future<Object?> postData(
    String path,
    Object? payload, {
    Map<String, String> headers = const {},
  }) => _send(
    'POST',
    path,
    () => _client.post(
      AppConfig.apiBaseUri.resolve(path),
      headers: _headers(headers),
      body: jsonEncode(payload),
    ),
  );

  Future<Object?> patchData(
    String path,
    Object? payload, {
    Map<String, String> headers = const {},
  }) => _send(
    'PATCH',
    path,
    () => _client.patch(
      AppConfig.apiBaseUri.resolve(path),
      headers: _headers(headers),
      body: jsonEncode(payload),
    ),
  );

  Future<Object?> putData(
    String path,
    Object? payload, {
    Map<String, String> headers = const {},
  }) => _send(
    'PUT',
    path,
    () => _client.put(
      AppConfig.apiBaseUri.resolve(path),
      headers: _headers(headers),
      body: jsonEncode(payload),
    ),
  );

  Future<Object?> get(
    String path, {
    Map<String, String> headers = const {},
    Map<String, String>? queryParameters,
  }) => _send(
    'GET',
    path,
    () => _client.get(
      AppConfig.apiBaseUri
          .resolve(path)
          .replace(queryParameters: queryParameters),
      headers: _headers(headers),
    ),
  );

  Map<String, String> _headers(Map<String, String> additional) => {
    'Content-Type': 'application/json',
    'Accept': 'application/json',
    ...additional,
  };

  Future<Object?> _send(
    String method,
    String path,
    Future<http.Response> Function() request,
  ) async {
    int? authStatus;
    String? authCorrelation;
    try {
      _authDiagnostic(method, path, 'request-start');
      _authDiagnostic(method, path, 'client-dispatch');
      final response = await request().timeout(AppConfig.requestTimeout);
      final correlationId = response.headers['x-correlation-id'];
      authStatus = response.statusCode;
      authCorrelation = correlationId;
      _authDiagnostic(
        method,
        path,
        'response-received',
        status: authStatus,
        correlation: authCorrelation,
      );
      if (response.body.isEmpty) {
        _debugFailure(method, path, 'empty-response', correlationId);
        throw const FormatException('Empty response.');
      }
      final decoded = jsonDecode(response.body);
      if (decoded is! Map<String, dynamic>) {
        _debugFailure(method, path, 'invalid-envelope', correlationId);
        throw const FormatException('Invalid envelope.');
      }
      final body = decoded;
      if (response.statusCode >= 200 &&
          response.statusCode < 300 &&
          body['success'] == true) {
        _authDiagnostic(
          method,
          path,
          'completed',
          status: authStatus,
          correlation: authCorrelation,
        );
        return body['data'];
      }
      final error = body['error'];
      final failure = switch (response.statusCode) {
        400 => ApiFailure.validation,
        401 => ApiFailure.unauthorized,
        403 => ApiFailure.forbidden,
        404 => ApiFailure.notFound,
        409 => ApiFailure.conflict,
        422 => ApiFailure.ruleViolation,
        429 => ApiFailure.rateLimited,
        500 || 502 || 503 || 504 => ApiFailure.unavailable,
        _ => ApiFailure.unexpected,
      };
      _debugFailure(method, path, 'http-${response.statusCode}', correlationId);
      throw ApiException(
        failure,
        error is Map && error['message'] is String
            ? error['message'] as String
            : _defaultMessage(response.statusCode),
        statusCode: response.statusCode,
        correlationId: correlationId,
      );
    } on ApiException catch (error) {
      _authDiagnostic(
        method,
        path,
        'failed',
        status: authStatus,
        correlation: authCorrelation,
        error: error,
        failure: error.failure.name,
      );
      rethrow;
    } on TimeoutException catch (error, stackTrace) {
      _authDiagnostic(
        method,
        path,
        'failed',
        status: authStatus,
        correlation: authCorrelation,
        error: error,
        failure: 'timeout',
      );
      _debugFailure(method, path, 'timeout', null, stackTrace);
      throw const ApiException(
        ApiFailure.timeout,
        'O tempo de resposta foi excedido. Tente novamente.',
      );
    } on SocketException catch (error, stackTrace) {
      _authDiagnostic(
        method,
        path,
        'failed',
        status: authStatus,
        correlation: authCorrelation,
        error: error,
        failure: 'connection',
      );
      _debugFailure(method, path, 'socket', null, stackTrace);
      throw const ApiException(
        ApiFailure.offline,
        'Sem conexão com a internet.',
      );
    } on http.ClientException catch (error, stackTrace) {
      _authDiagnostic(
        method,
        path,
        'failed',
        status: authStatus,
        correlation: authCorrelation,
        error: error,
        failure: error is http.RequestAbortedException
            ? 'cancelled'
            : 'transport',
      );
      _debugFailure(method, path, 'transport', null, stackTrace);
      throw const ApiException(
        ApiFailure.offline,
        'Não foi possível alcançar o serviço. Verifique sua conexão.',
      );
    } on FormatException catch (error, stackTrace) {
      _authDiagnostic(
        method,
        path,
        'failed',
        status: authStatus,
        correlation: authCorrelation,
        error: error,
        failure: 'response-format',
      );
      _debugFailure(method, path, 'format', null, stackTrace);
      throw const ApiException(
        ApiFailure.unexpected,
        'A resposta do serviço não possui o formato esperado.',
      );
    } on Exception catch (error, stackTrace) {
      _authDiagnostic(
        method,
        path,
        'failed',
        status: authStatus,
        correlation: authCorrelation,
        error: error,
        failure: error is TlsException ? 'tls' : 'local-exception',
      );
      _debugFailure(
        method,
        path,
        error.runtimeType.toString(),
        null,
        stackTrace,
      );
      throw const ApiException(
        ApiFailure.unavailable,
        'Não foi possível concluir a solicitação agora.',
      );
    }
  }

  bool _isAuthRequest(String method, String path) =>
      method == 'POST' &&
      (path == '/api/v1/auth/sign-in' || path == '/api/v1/auth/sign-up');

  // Temporary E17 Release diagnostics. Remove after the incident fix is verified.
  // Dispatch means the HTTP client was invoked, not that the API received bytes.
  void _authDiagnostic(
    String method,
    String path,
    String stage, {
    int? status,
    String? correlation,
    Object? error,
    String? failure,
  }) {
    if (!_isAuthRequest(method, path)) return;
    final flavor = switch (appFlavor) {
      'production' => 'production',
      'homologation' => 'homologation',
      'e2e' => 'e2e',
      _ => 'unknown',
    };
    final uri = AppConfig.apiBaseUri;
    final target = !AppConfig.isConfigured
        ? 'unconfigured'
        : uri.scheme == 'https' &&
              uri.host == 'rassappcontrolefin-1.onrender.com' &&
              uri.port == 443 &&
              uri.userInfo.isEmpty &&
              uri.query.isEmpty &&
              uri.fragment.isEmpty &&
              uri.path.isEmpty
        ? 'production-https'
        : uri.host == '10.0.2.2' ||
              uri.host == '127.0.0.1' ||
              uri.host == 'localhost'
        ? 'local'
        : 'other';
    // Accept only server trace-ID shapes. Never copy arbitrary header contents.
    final safeCorrelation =
        correlation != null &&
            RegExp(
                  r'^(?:[A-Za-z0-9]{1,32}:[A-Fa-f0-9]{8}|[a-f0-9]{32})$',
                ).stringMatch(correlation) ==
                correlation
        ? correlation
        : null;
    try {
      final event = jsonEncode({
        'operation': path == '/api/v1/auth/sign-in' ? 'sign-in' : 'sign-up',
        'environment': '$flavor/$target',
        'stage': stage,
        'httpStatus': status,
        'exceptionClass': error?.runtimeType.toString(),
        'failure': failure,
        'correlationId': safeCorrelation,
      });
      debugPrint('E17_AUTH_HTTP $event');
    } on Object {
      // Diagnostic delivery must never change authentication results.
    }
  }

  void _debugFailure(
    String method,
    String path,
    String reason,
    String? correlationId, [
    StackTrace? stackTrace,
  ]) {
    if (!kDebugMode || _isAuthRequest(method, path)) return;
    final correlation = correlationId == null
        ? ''
        : ' correlationId=$correlationId';
    debugPrint(
      'RASS_HTTP_FAILURE method=$method path=$path reason=$reason$correlation',
    );
    if (stackTrace != null) {
      debugPrintStack(label: 'RASS_HTTP_FAILURE_STACK', stackTrace: stackTrace);
    }
  }

  String _defaultMessage(int statusCode) => switch (statusCode) {
    400 => 'Revise os dados informados.',
    401 => 'Sua sessão não é mais válida.',
    403 => 'Você não possui permissão para esta operação.',
    404 => 'O recurso solicitado não foi encontrado.',
    409 => 'Os dados foram alterados. Atualize e tente novamente.',
    422 => 'Esta operação não atende às regras financeiras.',
    429 => 'Muitas solicitações. Aguarde um instante.',
    500 || 502 || 503 || 504 => 'O serviço está temporariamente indisponível.',
    _ => 'Não foi possível concluir a solicitação.',
  };
}
