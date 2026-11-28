import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:rassapp_controlefin/core/network/api_client.dart';
import 'package:rassapp_controlefin/core/config/app_config.dart';

void main() {
  const canary = 'private@example.invalid/password-token-cookie';
  const correlation = '0HNQ0182PQ1SV:00000001';
  const expectedEnvironment = String.fromEnvironment(
    'E17_EXPECTED_ENVIRONMENT',
    defaultValue: 'unknown/unconfigured',
  );
  final events = <Map<String, dynamic>>[];
  final rawMessages = <String>[];
  late DebugPrintCallback originalPrint;

  setUp(() {
    events.clear();
    rawMessages.clear();
    originalPrint = debugPrint;
    debugPrint = (String? message, {int? wrapWidth}) {
      if (message?.startsWith('E17_AUTH_HTTP ') ?? false) {
        rawMessages.add(message!);
        events.add(
          jsonDecode(message.substring('E17_AUTH_HTTP '.length))
              as Map<String, dynamic>,
        );
      }
    };
  });

  tearDown(() {
    debugPrint = originalPrint;
    expect(rawMessages.length, events.length);
    for (final message in rawMessages) {
      expect(message, isNot(contains(canary)));
      expect(message, isNot(contains('https://')));
      expect(message, isNot(contains('Bearer')));
      expect(
        jsonDecode(message.substring('E17_AUTH_HTTP '.length)),
        isA<Map>(),
      );
    }
    for (final event in events) {
      expect(event.keys.toSet(), {
        'operation',
        'environment',
        'stage',
        'httpStatus',
        'exceptionClass',
        'failure',
        'correlationId',
      });
    }
  });

  for (final operation in ['sign-in', 'sign-up']) {
    test(
      '$operation preserves successful response and outgoing request',
      () async {
        final client = ApiClient(
          client: MockClient((request) async {
            expect(request.url.scheme, 'https');
            expect(
              request.url,
              AppConfig.apiBaseUri.resolve('/api/v1/auth/$operation'),
            );
            expect(request.url.path, '/api/v1/auth/$operation');
            expect(jsonDecode(request.body), {
              'email': canary,
              'password': canary,
            });
            expect(request.headers['authorization'], 'Bearer $canary');
            return http.Response(
              jsonEncode({
                'success': true,
                'data': {'value': canary},
              }),
              200,
              headers: {'x-correlation-id': correlation, 'set-cookie': canary},
            );
          }),
        );
        final result = await client.post(
          '/api/v1/auth/$operation',
          {'email': canary, 'password': canary},
          headers: {'Authorization': 'Bearer $canary'},
        );
        expect(result, {'value': canary});
        expect(events.map((e) => e['stage']), [
          'request-start',
          'client-dispatch',
          'response-received',
          'completed',
        ]);
        expect(events.every((e) => e['operation'] == operation), isTrue);
        expect(
          events.every((e) => e['environment'] == expectedEnvironment),
          isTrue,
        );
        expect(events.last['httpStatus'], 200);
        expect(events.last['correlationId'], correlation);
      },
    );
  }

  for (final entry in {
    401: ApiFailure.unauthorized,
    403: ApiFailure.forbidden,
    503: ApiFailure.unavailable,
  }.entries) {
    final status = entry.key;
    test('HTTP $status preserves failure, message and correlation', () async {
      final client = ApiClient(
        client: MockClient(
          (_) async => http.Response(
            jsonEncode({
              'success': false,
              'error': {'message': canary},
            }),
            status,
            headers: {'x-correlation-id': correlation},
          ),
        ),
      );
      await expectLater(
        client.post('/api/v1/auth/sign-in', {'password': canary}),
        throwsA(
          isA<ApiException>()
              .having((e) => e.failure, 'failure', entry.value)
              .having((e) => e.message, 'message', canary)
              .having((e) => e.statusCode, 'status', status)
              .having((e) => e.correlationId, 'correlation', correlation),
        ),
      );
      expect(events.last['stage'], 'failed');
      expect(events.last['httpStatus'], status);
      expect(events.last['failure'], entry.value.name);
      expect(events.last['correlationId'], correlation);
    });
  }

  for (final body in ['', '{invalid', '[]']) {
    test(
      'malformed response retains HTTP metadata only in diagnostics ($body)',
      () async {
        final client = ApiClient(
          client: MockClient(
            (_) async => http.Response(
              body,
              502,
              headers: {'x-correlation-id': correlation},
            ),
          ),
        );
        await expectLater(
          client.post('/api/v1/auth/sign-in', {}),
          throwsA(
            isA<ApiException>()
                .having((e) => e.failure, 'failure', ApiFailure.unexpected)
                .having((e) => e.correlationId, 'existing behavior', isNull),
          ),
        );
        expect(events.last['failure'], 'response-format');
        expect(events.last['httpStatus'], 502);
        expect(events.last['correlationId'], correlation);
      },
    );
  }

  final failures = <(Exception, ApiFailure, String)>[
    (const SocketException(canary), ApiFailure.offline, 'connection'),
    (HandshakeException(canary), ApiFailure.unavailable, 'tls'),
    (TimeoutException(canary), ApiFailure.timeout, 'timeout'),
    (http.ClientException(canary), ApiFailure.offline, 'transport'),
    (
      http.RequestAbortedException(
        Uri.parse('https://example.invalid/$canary'),
      ),
      ApiFailure.offline,
      'cancelled',
    ),
    (Exception(canary), ApiFailure.unavailable, 'local-exception'),
  ];
  for (final (exception, expected, classification) in failures) {
    test('$classification preserves mapping without message logging', () async {
      final client = ApiClient(client: MockClient((_) => throw exception));
      await expectLater(
        client.post('/api/v1/auth/sign-in', {'password': canary}),
        throwsA(
          isA<ApiException>()
              .having((e) => e.failure, 'failure', expected)
              .having((e) => e.statusCode, 'no HTTP response', isNull),
        ),
      );
      expect(events.last['stage'], 'failed');
      expect(events.last['failure'], classification);
      expect(events.last['exceptionClass'], exception.runtimeType.toString());
      expect(events.last['httpStatus'], isNull);
      expect(events.last['correlationId'], isNull);
    });
  }

  test(
    'untrusted correlation header is excluded only from diagnostics',
    () async {
      final client = ApiClient(
        client: MockClient(
          (_) async => http.Response(
            '{"success":false}',
            503,
            headers: {'x-correlation-id': canary},
          ),
        ),
      );
      await expectLater(
        client.post('/api/v1/auth/sign-in', {}),
        throwsA(
          isA<ApiException>().having(
            (e) => e.correlationId,
            'unchanged header',
            canary,
          ),
        ),
      );
      expect(events.last['correlationId'], isNull);
    },
  );

  test('other paths and methods produce no E17 diagnostics', () async {
    final client = ApiClient(
      client: MockClient(
        (_) async => http.Response('{"success":true,"data":[]}', 200),
      ),
    );
    await client.get('/api/v1/auth/sign-in');
    await client.postData('/api/v1/auth/renew', {'sessionToken': canary});
    await client.postData('/api/v1/transactions', {'description': canary});
    expect(events, isEmpty);
  });

  test('diagnostic sink failure cannot change authentication result', () async {
    debugPrint = (String? message, {int? wrapWidth}) =>
        throw StateError(canary);
    final client = ApiClient(
      client: MockClient(
        (_) async => http.Response('{"success":true,"data":{"ok":true}}', 200),
      ),
    );
    expect(await client.post('/api/v1/auth/sign-in', {}), {'ok': true});
  });
}
