// Separate ephemeral Android QA entrypoint. No import of product code.
import 'package:material_ui/material_ui.dart';

import 'lab_channel.dart';

void main() {
  LabRunIdentity? identity;
  try {
    identity = LabRunIdentity.fromBuild(
      run: const String.fromEnvironment('CRAFTOS_QA_RUN'),
      caPemBase64: const String.fromEnvironment('CRAFTOS_QA_CA_PEM_B64'),
      expectedCaPin: const String.fromEnvironment('CRAFTOS_QA_CA_SHA256'),
    );
  } catch (_) {
    // No configuration, identity or certificate information is printed.
  }
  runApp(MaterialApp(home: LabProbePage(identity: identity)));
}

class LabProbePage extends StatefulWidget {
  const LabProbePage({required this.identity, super.key});
  final LabRunIdentity? identity;

  @override
  State<LabProbePage> createState() => _LabProbePageState();
}

class _LabProbePageState extends State<LabProbePage>
    with WidgetsBindingObserver {
  LabStatusProbe? _probe;
  bool _foreground = false;
  bool _started = false;
  bool _sealed = false;
  LabProbeResult? _result;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    final identity = widget.identity;
    if (identity != null) _probe = LabStatusProbe(identity);
    final lifecycle = WidgetsBinding.instance.lifecycleState;
    _foreground = lifecycle == AppLifecycleState.resumed;
  }

  void _seal() {
    _sealed = true;
    _probe?.seal();
    _result = LabProbeResult.sealed;
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed && !_sealed && !_foreground) {
      setState(() => _foreground = true);
    } else if (state != AppLifecycleState.resumed && _foreground && !_sealed) {
      setState(() {
        _foreground = false;
        _seal();
      });
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _seal();
    super.dispose();
  }

  Future<void> _test() async {
    final probe = _probe;
    if (probe == null || !_foreground || _started || _sealed) return;
    setState(() => _started = true);
    final result = await probe.readOnce();
    if (!mounted || _sealed) return;
    setState(() => _result = result);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('CraftOS HTTPS-Testkanal (nur QA)')),
    body: SafeArea(
      child: ListView(
        padding: const EdgeInsets.all(24),
        children: [
          const Text('Isolierte synthetische Statusprobe. Keine Anmeldung oder Kundendaten.'),
          const SizedBox(height: 16),
          Semantics(
            liveRegion: true,
            child: Text(
              _sealed
                  ? 'QA-KANAL GESCHLOSSEN'
                  : _probe == null
                  ? 'QA-KONFIGURATION UNGÜLTIG'
                  : switch (_result) {
                      LabProbeResult.ready => 'QA-TLS-STATUS OK',
                      LabProbeResult.unavailable => 'QA-TLS-STATUS NICHT VERFÜGBAR',
                      LabProbeResult.sealed => 'QA-KANAL GESCHLOSSEN',
                      null => _started ? 'QA-PRÜFUNG LÄUFT' : 'QA-NICHT GEPRÜFT',
                    },
            ),
          ),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: _probe == null || !_foreground || _started || _sealed
                ? null
                : _test,
            child: const Text('Einmal prüfen'),
          ),
        ],
      ),
    ),
  );
}
