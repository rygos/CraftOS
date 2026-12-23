import 'package:craftos_mobile/design_system.dart';
import 'package:material_ui/material_ui.dart';

class CraftBar extends StatelessWidget {
  const CraftBar({
    required this.onModeChange,
    this.title = 'CraftOS',
    this.onBack,
    super.key,
  });

  final String title;
  final VoidCallback? onBack;
  final VoidCallback? onModeChange;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final colors = theme.colorScheme;
    return DecoratedBox(
      decoration: BoxDecoration(
        color: colors.surface,
        border: Border(bottom: BorderSide(color: colors.outlineVariant)),
      ),
      child: Padding(
        padding: const EdgeInsetsDirectional.fromSTEB(16, 8, 12, 8),
        child: Row(
          children: [
            if (onBack != null)
              IconButton(
                tooltip: 'Zurück',
                onPressed: onBack,
                icon: const Icon(Icons.arrow_back),
              )
            else
              CustomPaint(
                size: const Size.square(32),
                painter: _Mark(colors.onSurface, colors.primary),
              ),
            const SizedBox(width: CraftDesign.space2),
            Expanded(
              child: Text(
                title,
                style: theme.textTheme.titleLarge?.copyWith(
                  color: colors.onSurface,
                  fontWeight: FontWeight.w800,
                  letterSpacing: -0.8,
                ),
              ),
            ),
            if (onModeChange != null)
              IconButton(
                tooltip: 'Dunkelmodus',
                isSelected: colors.brightness == Brightness.dark,
                icon: const Icon(Icons.dark_mode_outlined),
                selectedIcon: const Icon(Icons.light_mode_outlined),
                onPressed: onModeChange,
              ),
          ],
        ),
      ),
    );
  }
}

class _Mark extends CustomPainter {
  const _Mark(this.ink, this.brand);
  final Color ink;
  final Color brand;

  @override
  void paint(Canvas canvas, Size size) {
    canvas.save();
    canvas.scale(size.width / 36, size.height / 36);
    final edge = Path()
      ..moveTo(18, 1.5)
      ..lineTo(32, 9.6)
      ..lineTo(26, 13.2)
      ..lineTo(18, 8.6)
      ..lineTo(10, 13.2)
      ..lineTo(10, 22.7)
      ..lineTo(18, 27.3)
      ..lineTo(26, 22.7)
      ..lineTo(32, 26.3)
      ..lineTo(18, 34.5)
      ..lineTo(3.7, 26.3)
      ..lineTo(3.7, 9.6)
      ..close();
    canvas.drawPath(edge, Paint()..color = ink);
    final cube = Path()
      ..moveTo(18, 12)
      ..lineTo(23.3, 15.1)
      ..lineTo(23.3, 21.1)
      ..lineTo(18, 24.2)
      ..lineTo(12.7, 21.1)
      ..lineTo(12.7, 15.1)
      ..close();
    canvas.drawPath(cube, Paint()..color = brand);
    final top = Path()
      ..moveTo(18, 12)
      ..lineTo(23.3, 15.1)
      ..lineTo(18, 18.1)
      ..lineTo(12.7, 15.1)
      ..close();
    canvas.drawPath(top, Paint()..color = CraftDesign.accent);
    canvas.restore();
  }

  @override
  bool shouldRepaint(_Mark oldDelegate) =>
      oldDelegate.ink != ink || oldDelegate.brand != brand;
}
