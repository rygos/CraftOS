import 'package:material_ui/material_ui.dart';

abstract final class CraftDesign {
  static const accent = Color(0xffc6f36b);
  static const onAccent = Color(0xff16291b);
  static const space2 = 8.0;
  static const space3 = 12.0;
  static const space4 = 16.0;
  static const space6 = 24.0;
  static const space8 = 32.0;
  static const radius = 8.0;
  static const panelRadius = 12.0;
  static const target = 48.0;

  static ThemeData theme(Brightness brightness) {
    final dark = brightness == Brightness.dark;
    final primary = dark ? const Color(0xff82e4bc) : const Color(0xff06634e);
    final focus = dark ? const Color(0xff90caff) : const Color(0xff1558bd);
    final colors =
        ColorScheme.fromSeed(
          seedColor: primary,
          brightness: brightness,
        ).copyWith(
          primary: primary,
          onPrimary: dark ? onAccent : const Color(0xffffffff),
          secondary: accent,
          onSecondary: onAccent,
          surface: dark ? const Color(0xff192327) : const Color(0xffffffff),
          onSurface: dark ? const Color(0xfff1f6f5) : const Color(0xff142125),
          onSurfaceVariant: dark
              ? const Color(0xffb3c2c6)
              : const Color(0xff56656d),
          outline: dark ? const Color(0xff7b929a) : const Color(0xff77868d),
          outlineVariant: dark
              ? const Color(0xff33454c)
              : const Color(0xffdde4e7),
          error: dark ? const Color(0xffffc0bb) : const Color(0xff932c2b),
        );
    return ThemeData(
      colorScheme: colors,
      visualDensity: VisualDensity.standard,
      scaffoldBackgroundColor: dark
          ? const Color(0xff10171b)
          : const Color(0xfff5f7f8),
      focusColor: focus,
      iconButtonTheme: IconButtonThemeData(
        style:
            IconButton.styleFrom(
              minimumSize: const Size.square(target),
              foregroundColor: colors.onSurface,
              focusColor: focus.withValues(alpha: 0.18),
            ).copyWith(
              side: WidgetStateProperty.resolveWith(
                (states) => states.contains(WidgetState.focused)
                    ? BorderSide(color: focus, width: 3)
                    : BorderSide.none,
              ),
            ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: ButtonStyle(
          minimumSize: const WidgetStatePropertyAll(Size(target, target)),
          foregroundColor: WidgetStatePropertyAll(colors.onSurface),
          backgroundColor: WidgetStatePropertyAll(colors.surface),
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
                ? BorderSide(color: focus, width: 3)
                : BorderSide(color: colors.outline),
          ),
        ),
      ),
    );
  }
}

enum CraftTone {
  neutral(
    0xffeef2f4,
    0xff46575e,
    0xff26373e,
    0xffd8e4e6,
    Icons.schedule_outlined,
  ),
  success(
    0xffdef8eb,
    0xff085c40,
    0xff163f34,
    0xff9ceeca,
    Icons.check_circle_outline,
  ),
  warning(
    0xfffff3d4,
    0xff744506,
    0xff47391e,
    0xffffdc8c,
    Icons.warning_amber_rounded,
  ),
  danger(0xffffe9e8, 0xff932c2b, 0xff4a282c, 0xffffc0bb, Icons.error_outline);

  const CraftTone(
    this.lightSurface,
    this.lightInk,
    this.darkSurface,
    this.darkInk,
    this.icon,
  );
  final int lightSurface;
  final int lightInk;
  final int darkSurface;
  final int darkInk;
  final IconData icon;

  Color background(Brightness brightness) =>
      Color(brightness == Brightness.dark ? darkSurface : lightSurface);
  Color foreground(Brightness brightness) =>
      Color(brightness == Brightness.dark ? darkInk : lightInk);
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
          ? OutlinedButton.styleFrom(
              foregroundColor: Theme.of(context).colorScheme.onSurfaceVariant,
            )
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
      border: Border.all(color: Theme.of(context).colorScheme.outlineVariant),
      borderRadius: BorderRadius.circular(CraftDesign.panelRadius),
    ),
    child: Padding(
      padding: const EdgeInsets.all(CraftDesign.space4),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Semantics(
            header: true,
            child: Text(
              title,
              style: Theme.of(context).textTheme.titleMedium
                  ?.copyWith(fontWeight: FontWeight.w700),
            ),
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
            color: tone.background(Theme.of(context).brightness),
            borderRadius: BorderRadius.circular(CraftDesign.radius),
          ),
          child: Padding(
            padding: const EdgeInsets.symmetric(
              horizontal: CraftDesign.space2,
              vertical: 4,
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Icon(
                  tone.icon,
                  size: 18,
                  color: tone.foreground(Theme.of(context).brightness),
                ),
                const SizedBox(width: CraftDesign.space2),
                Flexible(
                  child: Text(
                    label,
                    style: TextStyle(
                      color: tone.foreground(Theme.of(context).brightness),
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
      const SizedBox(height: CraftDesign.space2),
      Semantics(container: true, liveRegion: true, child: Text(detail)),
    ],
  );
}
