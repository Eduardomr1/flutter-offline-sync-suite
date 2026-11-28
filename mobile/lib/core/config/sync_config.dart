class SyncConfig {
  const SyncConfig({
    required this.apiBaseUrl,
    required this.deviceId,
    this.pullPageSize = 100,
    this.maxRetryAttempts = 5,
    this.baseBackoff = const Duration(seconds: 2),
    this.maxBackoff = const Duration(minutes: 2),
  });

  final String apiBaseUrl;
  final String deviceId;
  final int pullPageSize;
  final int maxRetryAttempts;
  final Duration baseBackoff;
  final Duration maxBackoff;

  factory SyncConfig.fromEnvironment() {
    const baseUrl = String.fromEnvironment(
      'SYNC_API_BASE_URL',
      defaultValue: 'http://10.0.2.2:8080',
    );
    const deviceId = String.fromEnvironment(
      'SYNC_DEVICE_ID',
      defaultValue: 'flutter-field-unit-01',
    );
    return const SyncConfig(
      apiBaseUrl: baseUrl,
      deviceId: deviceId,
    );
  }
}
