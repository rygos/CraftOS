import 'dart:async';

import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/measurement/rectangle_sketch.dart'
    show LengthUnit;
import 'package:craftos_mobile/measurement/synthetic_reading.dart';
import 'package:flutter/gestures.dart' show kDoubleTapTimeout;
import 'package:material_ui/material_ui.dart';

/// Standalone demonstration with fixed synthetic replies and no output channel.
class SyntheticReadingPreview extends StatefulWidget {
  const SyntheticReadingPreview({super.key});

  @override
  State<SyntheticReadingPreview> createState() =>
      _SyntheticReadingPreviewState();
}

class _SyntheticReadingPreviewState extends State<SyntheticReadingPreview> {
  static const _samples = {
    ReadingOrigin.simulatedLaser: ('1.000', LengthUnit.metres, '1,000'),
    ReadingOrigin.simulatedLidar: ('245,5', LengthUnit.centimetres, '245.5'),
    ReadingOrigin.simulatedAr: ('960', LengthUnit.millimetres, '0960'),
  };

  final _draft = LengthDraft();
  final _manual = TextEditingController();
  SimulationAttempt? _attempt;
  bool _testGrant = true;
  String? _notice;
  int _step = 0;
  Timer? _tapGuard;

  @override
  void dispose() {
    _tapGuard?.cancel();
    _manual.dispose();
    super.dispose();
  }

  Widget _action(String label, VoidCallback action) {
    // A queued tap from an earlier step must not act on a new preview.
    final step = _step;
    return OutlinedButton(
      onPressed: () {
        if (!mounted || step != _step) return;
        setState(() {
          _step++;
          _notice = null;
          action();
          // The new buttons may occupy the source's former screen position.
          _tapGuard?.cancel();
          _tapGuard = null;
          if (_draft.pending != null) {
            _tapGuard = Timer(kDoubleTapTimeout, () {
              setState(() => _tapGuard = null);
            });
          }
        });
      },
      child: Text(label),
    );
  }

  void _simulate(ReadingOrigin origin) {
    final attempt = _draft.beginSimulation(origin, simulatedGrant: _testGrant);
    if (attempt == null) return;
    _attempt = attempt;
    final (input, unit, _) = _samples[origin]!;
    _draft.receive(attempt, SimulatedResult.value, input: input, unit: unit);
  }

  Widget _choose() => CraftPanel(
    title: 'Länge prüfen',
    children: [
      if (_notice case final message?)
        Semantics(container: true, liveRegion: true, child: Text(message)),
      if (_testGrant) ...[
        const Text('Beispiel auswählen'),
        for (final origin in _samples.keys)
          _action(origin.label, () => _simulate(origin)),
        const Divider(height: CraftDesign.space6),
      ],
      const Text('Manuelle Eingabe'),
      TextField(
        controller: _manual,
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        autocorrect: false,
        enableSuggestions: false,
        decoration: const InputDecoration(labelText: 'Länge in m'),
      ),
      _action('Eingabe prüfen', () {
        if (_draft.proposeManual(_manual.text, LengthUnit.metres) == null) {
          _notice =
              '0,001 bis 999,999 m mit höchstens 3 Nachkommastellen eingeben.';
        }
      }),
    ],
  );

  Widget _review(LengthReading reading) {
    final attempt = _attempt;
    final confirmed = _draft.accepted != null;
    return CraftPanel(
      title: 'Messwert',
      children: [
        Semantics(
          container: true,
          liveRegion: true,
          child: Text(
            '${confirmed ? "Im Testentwurf bestätigt" : "Vor Bestätigung prüfen"}\n'
            '${reading.label}\nOriginalwert ${reading.input} ${reading.unit.symbol}',
          ),
        ),
        if (!confirmed) ...[
          const SizedBox(height: CraftDesign.space3),
          _action('Abbrechen', () {
            _draft.discard(reading);
            _attempt = null;
            _notice = 'Abgebrochen. Kein Wert bestätigt.';
          }),
          _action('Im Testentwurf bestätigen', () {
            _draft.confirm(reading, currentSimulatedGrant: _testGrant);
          }),
          if (attempt != null) ...[
            const Divider(height: CraftDesign.space6),
            const Text('Fehler simulieren'),
            _action('Testfreigabe entziehen', () {
              _testGrant = false;
              _draft.receive(attempt, SimulatedResult.withdrawn);
              _attempt = null;
              _notice = 'Testfreigabe entzogen. Kein Wert bestätigt.';
            }),
            _action('Zweite Antwort mit anderer Schreibweise', () {
              final (_, unit, other) = _samples[attempt.origin]!;
              _draft.receive(
                attempt,
                SimulatedResult.value,
                input: other,
                unit: unit,
              );
              _attempt = null;
              _notice = 'Antworten widersprechen sich. Kein Wert bestätigt.';
            }),
          ],
        ],
      ],
    );
  }

  @override
  Widget build(BuildContext context) {
    final reading = _draft.accepted ?? _draft.pending;
    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          key: ValueKey((_draft.pending, _draft.accepted)),
          padding: const EdgeInsets.all(CraftDesign.space4),
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 520),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  const Text(
                    'Demo ohne echte Messung. Keine Speicherung oder Übertragung.',
                  ),
                  const SizedBox(height: CraftDesign.space3),
                  if (reading == null)
                    _choose()
                  else
                    IgnorePointer(
                      ignoring: _tapGuard != null,
                      child: _review(reading),
                    ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
