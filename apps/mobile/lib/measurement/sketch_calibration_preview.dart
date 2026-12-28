import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/measurement/rectangle_sketch.dart'
    show LengthUnit;
import 'package:craftos_mobile/measurement/sketch_calibration.dart';
import 'package:material_ui/material_ui.dart';

/// Fixed synthetic sketch. Only the revision is supplied by the test harness.
class SketchCalibrationPreview extends StatefulWidget {
  const SketchCalibrationPreview({required this.revision, super.key});
  final int? revision;

  @override
  State<SketchCalibrationPreview> createState() => _PreviewState();
}

class _PreviewState extends State<SketchCalibrationPreview> {
  final _session = SketchCalibration(1);
  late SketchRevision? _revision;
  LengthUnit? _unit;
  Object _editor = Object();
  String _input = '';
  ScaleReference? _pending;
  bool _invalid = false;
  int _edit = 0;

  @override
  void initState() {
    super.initState();
    _revision = _session.beginRevision(widget.revision);
  }

  @override
  void didUpdateWidget(SketchCalibrationPreview oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.revision == widget.revision) return;
    _discard();
    _revision = _session.beginRevision(widget.revision);
    _unit = null;
    _editor = Object();
    _input = '';
  }

  void _discard() {
    _edit++;
    if (_pending case final ref?) _session.discard(ref);
    _pending = null;
    _invalid = false;
  }

  String _value(String label, SketchMeasure m) {
    final fraction = m.denominator == BigInt.one ? '' : '/${m.denominator}';
    return '$label\n${m.derivation} = ${m.numerator}$fraction ${m.unit}';
  }

  String _results(SketchRevision r) {
    final a = r.point(0, 0), b = r.point(40, 0), c = r.point(40, 30);
    final length = _session.length(a, b);
    final width = _session.length(b, c);
    final area = _session.rectangleArea([a, b, c, r.point(0, 30), a]);
    if (length == null || width == null || area == null) {
      return 'Außerhalb des Messbereichs. Keine Ergebnisse.';
    }
    return [
      _value('Länge', length),
      _value('Breite', width),
      _value('Fläche', area),
    ].join('\n');
  }

  Widget _panel(SketchRevision r) {
    final edit = _edit;
    final editor = _editor;
    final selected = _unit;
    final confirmed = _session.confirmed;
    final ref = confirmed ?? _pending;
    bool editable() =>
        mounted && identical(r, _revision) && _session.confirmed == null;
    // A queued button action belongs to the exact edit that rendered it.
    bool currentAction() => editable() && edit == _edit;
    final color = Theme.of(context).colorScheme.primary;
    return CraftPanel(
      title: 'Demo · Skizze 1 · Revision ${r.number}',
      children: [
        const Text(
          'Synthetisches Rechteck · 40 × 30 Rastereinheiten (RE). Keine Speicherung oder Übernahme.',
        ),
        Center(
          child: SizedBox(
            width: 160,
            child: AspectRatio(
              aspectRatio: 4 / 3,
              child: DecoratedBox(
                decoration: BoxDecoration(
                  border: Border.all(color: color, width: 2),
                ),
                child: Align(
                  alignment: Alignment.topLeft,
                  child: FractionallySizedBox(
                    widthFactor: 0.25,
                    child: Container(height: 6, color: color),
                  ),
                ),
              ),
            ),
          ),
        ),
        const Text('Referenz oben links von (0, 0) bis (10, 0) · 10 RE'),
        if (confirmed == null) ...[
          const Text('Einheit wählen'),
          Wrap(
            spacing: 8,
            children: [
              for (final unit in LengthUnit.values)
                Semantics(
                  selected: unit == _unit,
                  child: OutlinedButton(
                    onPressed: () {
                      if (!currentAction() || _unit == unit) return;
                      setState(() {
                        _discard();
                        _input = '';
                        _unit = unit;
                        _editor = Object();
                      });
                    },
                    child: Text(unit.symbol, semanticsLabel: unit.label),
                  ),
                ),
            ],
          ),
          TextField(
            key: ObjectKey(editor),
            enabled: _unit != null,
            decoration: InputDecoration(
              labelText: _unit == null ? 'Länge' : 'Länge in ${_unit!.symbol}',
            ),
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            onChanged: (text) {
              if (!editable() || selected != _unit) return;
              if (!identical(editor, _editor)) return;
              setState(() {
                _discard();
                _input = text;
              });
            },
          ),
          OutlinedButton(
            onPressed: () {
              if (!currentAction()) return;
              setState(() {
                _edit++;
                _pending = _session.propose(
                  start: r.point(0, 0),
                  end: r.point(10, 0),
                  input: _input,
                  unit: _unit,
                );
                _invalid = _pending == null;
              });
            },
            child: const Text('Referenz prüfen'),
          ),
        ],
        Semantics(
          container: true,
          liveRegion: true,
          child: Text(
            ref == null
                ? (_invalid
                      ? 'Einheit und Länge prüfen.'
                      : 'Kein bestätigter Maßstab.')
                : '${confirmed == null ? "Vorschlag" : "Bestätigt"} · ${ref.input} ${ref.unit.symbol}\n'
                      '${ref.mm} mm / ${ref.steps} RE'
                      '${confirmed == null ? "" : "\n${_results(r)}"}',
          ),
        ),
        if (ref != null && confirmed == null)
          OutlinedButton(
            onPressed: () {
              if (!editable() || !identical(ref, _pending)) return;
              setState(() {
                if (_session.confirm(ref)) _pending = null;
              });
            },
            child: const Text('Maßstab bestätigen'),
          ),
      ],
    );
  }

  @override
  Widget build(BuildContext context) {
    final r = _revision;
    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          key: ObjectKey(r),
          padding: const EdgeInsets.all(CraftDesign.space4),
          child: r == null
              ? Semantics(
                  liveRegion: true,
                  child: const Text('Demo · Keine gültige Skizzenrevision.'),
                )
              : _panel(r),
        ),
      ),
    );
  }
}
