import 'package:material_ui/material_ui.dart';

// Semantic counterparts of apps/web/src/style.css, not a Flutter widget port.
abstract final class CraftDesign {
  static const canvas = Color(0xfff6f3ec);
  static const surface = Color(0xfffffdf8);
  static const ink = Color(0xff1d1a16);
  static const muted = Color(0xff565049);
  static const border = Color(0xffb7ad9e);
  static const brand = Color(0xff214e42);
  static const focus = Color(0xff194f89);
  static const onBrand = Color(0xffffffff);
  static const space2 = 8.0;
  static const space3 = 12.0;
  static const space4 = 16.0;
  static const space6 = 24.0;
  static const space8 = 32.0;
  static const radius = 8.0;
  static const target = 48.0;

  static ThemeData theme() {
    final colors = ColorScheme.fromSeed(seedColor: brand).copyWith(
      primary: brand,
      onPrimary: onBrand,
      surface: surface,
      onSurface: ink,
      onSurfaceVariant: muted,
      outline: border,
      error: const Color(0xff862c23),
    );
    return ThemeData(
      colorScheme: colors,
      scaffoldBackgroundColor: canvas,
      appBarTheme: const AppBarTheme(
        backgroundColor: brand,
        foregroundColor: onBrand,
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: ButtonStyle(
          alignment: AlignmentDirectional.centerStart,
          minimumSize: const WidgetStatePropertyAll(Size(target, target)),
          padding: const WidgetStatePropertyAll(
            EdgeInsets.symmetric(horizontal: space4, vertical: space3),
          ),
          shape: const WidgetStatePropertyAll(
            RoundedRectangleBorder(
              borderRadius: BorderRadius.all(Radius.circular(radius)),
            ),
          ),
          side: WidgetStateProperty.resolveWith(
            (states) => states.contains(WidgetState.focused)
                ? const BorderSide(color: focus, width: 3)
                : const BorderSide(color: brand),
          ),
        ),
      ),
    );
  }
}

enum CraftTone {
  neutral(Color(0xffece9e1), Color(0xff4b453c)),
  success(Color(0xffe0ede6), Color(0xff214e42)),
  warning(Color(0xfffff1d4), Color(0xff68460a)),
  danger(Color(0xfff8e6e2), Color(0xff862c23));

  const CraftTone(this.background, this.foreground);
  final Color background;
  final Color foreground;
}

class CraftActionButton extends StatefulWidget {
  const CraftActionButton({
    required this.label,
    required this.busy,
    required this.onPressed,
    super.key,
  });
  final String label;
  final bool busy;
  final VoidCallback onPressed;

  @override
  State<CraftActionButton> createState() => _CraftActionButtonState();
}

class _CraftActionButtonState extends State<CraftActionButton> {
  bool _focused = false;

  @override
  Widget build(BuildContext context) => Semantics(
    container: true,
    button: true,
    focusable: true,
    focused: _focused,
    enabled: !widget.busy,
    onTap: widget.busy ? null : widget.onPressed,
    excludeSemantics: true,
    label: widget.label,
    child: OutlinedButton(
      // Keep native keyboard focus during the check, but disable activation.
      onPressed: widget.busy ? () {} : widget.onPressed,
      onFocusChange: (focused) => setState(() => _focused = focused),
      style: widget.busy
          ? OutlinedButton.styleFrom(foregroundColor: CraftDesign.muted)
          : null,
      child: Text(widget.label),
    ),
  );
}

class CraftPanel extends StatelessWidget {
  const CraftPanel({required this.title, required this.children, super.key});
  final String title;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) => DecoratedBox(
    decoration: BoxDecoration(
      color: Theme.of(context).colorScheme.surface,
      border: Border.all(color: CraftDesign.border),
      borderRadius: BorderRadius.circular(CraftDesign.radius),
    ),
    child: Padding(
      padding: const EdgeInsets.all(CraftDesign.space4),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Semantics(
            header: true,
            child: Text(title, style: Theme.of(context).textTheme.titleLarge),
          ),
          const SizedBox(height: CraftDesign.space3),
          ...children,
        ],
      ),
    ),
  );
}

class CraftStatusNotice extends StatelessWidget {
  const CraftStatusNotice({
    required this.tone,
    required this.label,
    required this.detail,
    super.key,
  });
  final CraftTone tone;
  final String label;
  final String detail;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      // The full status text already conveys the badge label to assistive technology.
      ExcludeSemantics(
        child: DecoratedBox(
          decoration: BoxDecoration(
            color: tone.background,
            borderRadius: BorderRadius.circular(CraftDesign.radius),
          ),
          child: Padding(
            padding: const EdgeInsets.symmetric(
              horizontal: CraftDesign.space2,
              vertical: 4,
            ),
            child: Text(
              label,
              style: TextStyle(
                color: tone.foreground,
                fontWeight: FontWeight.w700,
              ),
            ),
          ),
        ),
      ),
      const SizedBox(height: CraftDesign.space2),
      Semantics(container: true, liveRegion: true, child: Text(detail)),
    ],
  );
}
