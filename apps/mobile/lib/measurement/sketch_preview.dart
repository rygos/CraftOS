import 'dart:math' as math;

import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/measurement/rectangle_sketch.dart';
import 'package:material_ui/material_ui.dart';

class SketchPreview extends StatelessWidget {
  const SketchPreview({super.key, required this.sketch});

  final RectangleSketch sketch;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final colors = theme.colorScheme;
    final a = sketch.lengthMm, b = sketch.widthMm;
    final totals = sketch.totals;
    final length = a == null ? null : LengthUnit.metres.format(a);
    final width = b == null ? null : LengthUnit.metres.format(b);
    return CraftPanel(
      title: 'Skizze',
      children: [
        if (a != null && b != null) ...[
          Semantics(
            label:
                'Rechteck, Länge $length Meter, Breite $width Meter. '
                'Kontur ${sketch.closed ? "geschlossen" : "offen"}.',
            excludeSemantics: true,
            child: Column(
              children: [
                Text('Länge $length m'),
                Row(
                  children: [
                    RotatedBox(quarterTurns: 3, child: Text('Breite $width m')),
                    const SizedBox(width: CraftDesign.space2),
                    Expanded(
                      child: CustomPaint(
                        size: const Size.fromHeight(136),
                        painter: _Contour(
                          ratio: a.toDouble() / b.toDouble(),
                          closed: sketch.closed,
                          color: colors.primary,
                          grid: colors.outlineVariant,
                        ),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
          const SizedBox(height: CraftDesign.space2),
          Text(
            'Schematisch · ohne Planmaßstab',
            style: theme.textTheme.bodySmall?.copyWith(
              color: colors.onSurfaceVariant,
            ),
          ),
          const Divider(height: CraftDesign.space6),
        ],
        Semantics(
          container: true,
          liveRegion: true,
          child: totals == null
              ? Text(
                  a == null || b == null
                      ? 'Einheit, Länge und Breite bestimmen die Skizze.'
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
                      '$length m × $width m',
                      '${totals.area} m²',
                    ),
                    if (totals.volume != null)
                      _result(
                        theme,
                        'Volumen',
                        '${totals.area} m² × ${LengthUnit.metres.format(sketch.heightMm!)} m',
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
      .replaceAll('×', 'mal');

  Widget _result(
    ThemeData theme,
    String title,
    String formula,
    String result,
  ) => Padding(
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

// Pixels are for illustration only. Keep narrow edges visible in the sketch.
class _Contour extends CustomPainter {
  const _Contour({
    required this.ratio,
    required this.closed,
    required this.color,
    required this.grid,
  });

  final double ratio;
  final bool closed;
  final Color color;
  final Color grid;

  @override
  void paint(Canvas canvas, Size size) {
    final middle = size.center(Offset.zero);
    final lines = Paint()..color = grid;
    for (var x = middle.dx % 16; x < size.width; x += 16) {
      canvas.drawLine(Offset(x, 0), Offset(x, size.height), lines);
    }
    for (var y = middle.dy % 16; y < size.height; y += 16) {
      canvas.drawLine(Offset(0, y), Offset(size.width, y), lines);
    }
    final w = size.width - 24, h = size.height - 24;
    final rect = Rect.fromCenter(
      center: middle,
      width: math.min(w, math.max(24.0, h * ratio)),
      height: math.min(h, math.max(24.0, w / ratio)),
    );
    final path = Path()
      ..moveTo(rect.left, rect.bottom)
      ..lineTo(rect.left, rect.top)
      ..lineTo(rect.right, rect.top)
      ..lineTo(rect.right, rect.bottom);
    if (closed) {
      path.close();
      canvas.drawPath(path, Paint()..color = color.withValues(alpha: 0.12));
    }
    final edge = Paint()
      ..color = color
      ..style = PaintingStyle.stroke
      ..strokeWidth = 3;
    canvas.drawPath(path, edge);
    for (final point in [
      rect.topLeft,
      rect.topRight,
      rect.bottomLeft,
      rect.bottomRight,
    ]) {
      canvas.drawCircle(point, 4, Paint()..color = color);
    }
  }

  @override
  bool shouldRepaint(_Contour oldDelegate) =>
      oldDelegate.ratio != ratio ||
      oldDelegate.closed != closed ||
      oldDelegate.color != color ||
      oldDelegate.grid != grid;
}
