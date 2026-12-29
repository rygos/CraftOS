import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/measurement/rectangle_sketch.dart';
import 'package:material_ui/material_ui.dart';

/// Separate transient editor state, owned and disposed by the measurement page.
final class LShapeDraft {
  final fields = List.generate(5, (_) => TextEditingController());
  LengthUnit? unit;
  bool closed = false;

  LShapeSketch get sketch => LShapeSketch(
    unit: unit,
    length: fields[0].text,
    width: fields[1].text,
    notchLength: fields[2].text,
    notchWidth: fields[3].text,
    height: fields[4].text,
    closed: closed,
  );

  bool get invalidInput => fields.any(
    (field) => field.text.isNotEmpty && unit?.parse(field.text) == null,
  );

  void select(LengthUnit next) {
    final previous = unit;
    if (previous == next || invalidInput) return;
    if (previous != null) {
      final converted = <TextEditingController, String>{};
      for (final field in fields) {
        if (field.text.isEmpty) continue;
        final mm = previous.parse(field.text);
        if (mm == null) return;
        converted[field] = next.format(mm);
      }
      converted.forEach((field, value) => field.text = value);
    }
    unit = next;
  }

  void reset() {
    for (final field in fields) {
      field.clear();
    }
    unit = null;
    closed = false;
  }

  void dispose() {
    for (final field in fields) {
      field.dispose();
    }
  }
}

class LShapeForm extends StatelessWidget {
  const LShapeForm({
    required this.draft,
    required this.onChanged,
    required this.onRectangle,
    super.key,
  });

  final LShapeDraft draft;
  final VoidCallback onChanged;
  final VoidCallback onRectangle;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final sketch = draft.sketch;
    final a = sketch.lengthMm, b = sketch.widthMm;
    final x = sketch.notchLengthMm, y = sketch.notchWidthMm;
    return CraftPanel(
      title: 'L-förmigen Raum ausmessen',
      children: [
        const Text(
          'Rechtwinkliger Raum mit einem Ausschnitt oben rechts. '
          'Länge verläuft waagerecht, Breite senkrecht. '
          'Außenmaße schließen den Ausschnitt mit ein. '
          'Die Höhe ist nur für das Volumen erforderlich.',
        ),
        const SizedBox(height: CraftDesign.space4),
        Text('Einheit', style: theme.textTheme.labelLarge),
        const SizedBox(height: CraftDesign.space2),
        Wrap(
          spacing: CraftDesign.space2,
          runSpacing: CraftDesign.space2,
          children: [
            for (final unit in LengthUnit.values)
              MergeSemantics(
                child: Semantics(
                  selected: unit == draft.unit,
                  child: OutlinedButton.icon(
                    icon: unit == draft.unit
                        ? const Icon(Icons.check, size: 18)
                        : null,
                    label: Text(unit.symbol, semanticsLabel: unit.label),
                    onPressed: draft.invalidInput
                        ? null
                        : () {
                            draft.select(unit);
                            onChanged();
                          },
                    style: unit == draft.unit
                        ? OutlinedButton.styleFrom(
                            backgroundColor: CraftDesign.accent,
                            foregroundColor: CraftDesign.onAccent,
                          )
                        : null,
                  ),
                ),
              ),
          ],
        ),
        if (draft.invalidInput)
          const Text(
            'Für den Einheitenwechsel ungültige Maße korrigieren oder löschen.',
          ),
        Text(
          switch (draft.unit) {
            null => 'Zuerst die gemeinsame Einheit wählen.',
            LengthUnit.metres =>
              '0,001 bis 999,999 m · max. 3 Nachkommastellen',
            LengthUnit.centimetres =>
              '0,1 bis 99999,9 cm · max. 1 Nachkommastelle',
            LengthUnit.millimetres => '1 bis 999999 mm · nur ganze Zahlen',
          },
          style: theme.textTheme.bodySmall,
        ),
        _input(context, 0, 'length', 'Außenlänge', a),
        _input(context, 1, 'width', 'Außenbreite', b),
        _input(
          context,
          2,
          'notchLength',
          'Ausschnitt L',
          x,
          error: x != null && a != null && x >= a
              ? 'Muss kleiner als die Außenlänge sein.'
              : null,
        ),
        _input(
          context,
          3,
          'notchWidth',
          'Ausschnitt B',
          y,
          error: y != null && b != null && y >= b
              ? 'Muss kleiner als die Außenbreite sein.'
              : null,
        ),
        _input(context, 4, 'height', 'Höhe (optional)', sketch.heightMm),
        Material(
          type: MaterialType.transparency,
          child: CheckboxListTile(
            contentPadding: EdgeInsets.zero,
            controlAffinity: ListTileControlAffinity.leading,
            title: const Text('Kontur schließen'),
            value: draft.closed,
            onChanged: (value) {
              draft.closed = value!;
              onChanged();
            },
          ),
        ),
        OutlinedButton.icon(
          icon: const Icon(Icons.restart_alt, size: 20),
          label: const Text('L-Form zurücksetzen'),
          onPressed: () {
            FocusScope.of(context).unfocus();
            draft.reset();
            onChanged();
          },
        ),
        OutlinedButton(
          onPressed: onRectangle,
          child: const Text('Zum Rechteck'),
        ),
        const Text(
          'Beide Entwürfe bleiben getrennt. Beim Verlassen des Aufmaßes '
          'werden alle Eingaben verworfen.',
        ),
      ],
    );
  }

  Widget _input(
    BuildContext context,
    int index,
    String id,
    String label,
    BigInt? mm, {
    String? error,
  }) {
    final field = draft.fields[index];
    final border = OutlineInputBorder(
      borderRadius: BorderRadius.circular(CraftDesign.radius),
    );
    final spoken = switch (id) {
      'notchLength' => 'Ausschnittlänge',
      'notchWidth' => 'Ausschnittbreite',
      _ => label,
    };
    return Padding(
      padding: const EdgeInsets.only(top: CraftDesign.space4),
      child: MergeSemantics(
        child: Semantics(
          identifier: 'craftos.measurement.lshape.$id',
          label: draft.unit == null ? spoken : '$spoken, ${draft.unit!.label}',
          child: TextField(
            controller: field,
            enabled: draft.unit != null,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            textInputAction: index == 4
                ? TextInputAction.done
                : TextInputAction.next,
            autocorrect: false,
            enableSuggestions: false,
            enableIMEPersonalizedLearning: false,
            autofillHints: null,
            onChanged: (_) => onChanged(),
            decoration: InputDecoration(
              label: ExcludeSemantics(child: Text(label)),
              suffix: draft.unit == null
                  ? null
                  : ExcludeSemantics(child: Text(draft.unit!.symbol)),
              border: border,
              focusedBorder: border.copyWith(
                borderSide: BorderSide(
                  color: Theme.of(context).focusColor,
                  width: 3,
                ),
              ),
              errorMaxLines: 4,
              errorText: field.text.isNotEmpty && mm == null
                  ? 'Maß und Nachkommastellen prüfen.'
                  : error,
            ),
          ),
        ),
      ),
    );
  }
}

class LShapePreview extends StatelessWidget {
  const LShapePreview({required this.sketch, super.key});
  final LShapeSketch sketch;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final totals = sketch.totals;
    final edges = sketch.edgesMm;
    final format = LengthUnit.metres.format;
    final a = sketch.lengthMm, b = sketch.widthMm;
    final x = sketch.notchLengthMm, y = sketch.notchWidthMm;
    final length = a == null ? null : format(a);
    final width = b == null ? null : format(b);
    final notchLength = x == null ? null : format(x);
    final notchWidth = y == null ? null : format(y);
    return CraftPanel(
      title: 'L-Skizze',
      children: [
        if (edges != null) ...[
          Semantics(
            label: 'L-Form mit Ausschnitt oben rechts. '
                'Kontur ${sketch.closed ? "geschlossen" : "offen"}.',
            excludeSemantics: true,
            child: CustomPaint(
              size: const Size.fromHeight(136),
              painter: _LContour(
                color: theme.colorScheme.primary,
                closed: sketch.closed,
              ),
            ),
          ),
          const Text('Schematisch · ohne Planmaßstab'),
          const Text('Seiten ab oben links im Uhrzeigersinn:'),
          for (var i = 0; i < edges.length; i++)
            Text('${i + 1}. Seite: ${format(edges[i])} m'),
        ],
        const Divider(height: CraftDesign.space6),
        Semantics(
          container: true,
          liveRegion: true,
          child: totals == null
              ? Text(
                  !sketch.validOutline
                      ? 'Vier gültige Maße erforderlich. Der Ausschnitt muss '
                            'in beiden Richtungen kleiner als das Außenmaß sein.'
                      : sketch.heightProvided && sketch.heightMm == null
                      ? 'Die eingetragene Höhe ist ungültig.'
                      : 'Die Kontur ist offen. Zum Berechnen die Kontur schließen.',
                )
              : Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    _result(
                      theme,
                      'Umfang',
                      '2 × ($length m + $width m)',
                      '${totals.perimeter} m',
                    ),
                    _result(
                      theme,
                      'Fläche',
                      '$length m × $width m − '
                          '$notchLength m × $notchWidth m',
                      '${totals.area} m²',
                    ),
                    if (totals.volume != null)
                      _result(
                        theme,
                        'Volumen',
                        '${totals.area} m² × ${format(sketch.heightMm!)} m',
                        '${totals.volume} m³',
                      )
                    else
                      const Text('Ohne Höhe kein Volumenergebnis.'),
                  ],
                ),
        ),
      ],
    );
  }

  String _spoken(String expression) => expression
      .replaceAll(' m³', ' Kubikmeter')
      .replaceAll(' m²', ' Quadratmeter')
      .replaceAll(' m', ' Meter')
      .replaceAll('×', 'mal')
      .replaceAll('−', 'minus');

  Widget _result(ThemeData theme, String title, String formula, String result) =>
      Padding(
        padding: const EdgeInsets.symmetric(vertical: 4),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(title, style: theme.textTheme.labelLarge),
            Wrap(
              spacing: CraftDesign.space2,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                Text('$formula =', semanticsLabel: '${_spoken(formula)} ergibt'),
                Text(
                  result,
                  semanticsLabel: _spoken(result),
                  style: theme.textTheme.titleMedium?.copyWith(
                    fontWeight: FontWeight.w700,
                    color: theme.colorScheme.primary,
                  ),
                ),
              ],
            ),
          ],
        ),
      );
}

/// Deliberately fixed schematic orientation, not a scaled drawing.
class _LContour extends CustomPainter {
  const _LContour({required this.color, required this.closed});
  final Color color;
  final bool closed;

  @override
  void paint(Canvas canvas, Size size) {
    if (size.width < 24 || size.height < 24) return;
    final left = 12.0, top = 12.0;
    final right = size.width - 12, bottom = size.height - 12;
    final midX = left + (right - left) * 0.6;
    final midY = top + (bottom - top) * 0.4;
    final path = Path()
      ..moveTo(left, top)
      ..lineTo(midX, top)
      ..lineTo(midX, midY)
      ..lineTo(right, midY)
      ..lineTo(right, bottom)
      ..lineTo(left, bottom);
    if (closed) {
      path.close();
      canvas.drawPath(path, Paint()..color = color.withValues(alpha: 0.12));
    }
    canvas.drawPath(
      path,
      Paint()
        ..color = color
        ..style = PaintingStyle.stroke
        ..strokeWidth = 3,
    );
  }

  @override
  bool shouldRepaint(_LContour oldDelegate) =>
      oldDelegate.color != color || oldDelegate.closed != closed;
}
