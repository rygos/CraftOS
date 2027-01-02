import 'package:craftos_mobile/craft_bar.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/measurement/l_shape_editor.dart';
import 'package:craftos_mobile/measurement/rectangle_sketch.dart';
import 'package:craftos_mobile/measurement/sketch_preview.dart';
import 'package:material_ui/material_ui.dart';

class MeasurementPage extends StatefulWidget {
  const MeasurementPage({required this.onModeChange, super.key});

  final VoidCallback? onModeChange;

  @override
  State<MeasurementPage> createState() => _MeasurementPageState();
}

class _MeasurementPageState extends State<MeasurementPage> {
  final _length = TextEditingController();
  final _width = TextEditingController();
  final _height = TextEditingController();
  final _lDraft = LShapeDraft();
  final _scroll = ScrollController();
  bool _showLShape = false;
  LengthUnit? _unit;
  bool _closed = false;

  @override
  void dispose() {
    _length.dispose();
    _width.dispose();
    _height.dispose();
    _lDraft.dispose();
    _scroll.dispose();
    super.dispose();
  }

  void _reset() {
    FocusScope.of(context).unfocus();
    setState(() {
      _length.clear();
      _width.clear();
      _height.clear();
      _unit = null;
      _closed = false;
    });
  }

  void _select(LengthUnit next) {
    final previous = _unit;
    if (previous == next) return;
    // Conversion preserves the physical lengths. Incomplete inputs stay editable.
    if (previous != null) {
      final converted = <TextEditingController, String>{};
      for (final field in [_length, _width, _height]) {
        if (field.text.isEmpty) continue;
        final mm = previous.parse(field.text);
        if (mm == null) return;
        converted[field] = next.format(mm);
      }
      converted.forEach((field, text) => field.text = text);
    }
    setState(() => _unit = next);
  }

  void _switchShape(bool lShape) {
    if (lShape == _showLShape) return;
    setState(() => _showLShape = lShape);
    if (_scroll.hasClients) _scroll.jumpTo(0);
  }

  @override
  Widget build(BuildContext context) {
    final sketch = RectangleSketch(
      unit: _unit,
      length: _length.text,
      width: _width.text,
      height: _height.text,
      closed: _closed,
    );
    final form = Semantics(
      container: true,
      explicitChildNodes: true,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Wrap(
            spacing: CraftDesign.space2,
            runSpacing: CraftDesign.space2,
            children: [
              _shapeButton('Rechteck', lShape: false),
              _shapeButton('L-Form', lShape: true),
            ],
          ),
          const SizedBox(height: CraftDesign.space4),
          if (_showLShape)
            LShapeForm(draft: _lDraft, onChanged: () => setState(() {}))
          else
            _form(sketch),
        ],
      ),
    );
    final preview = Semantics(
      container: true,
      explicitChildNodes: true,
      child: _showLShape
          ? LShapePreview(sketch: _lDraft.sketch)
          : SketchPreview(sketch: sketch),
    );
    return Scaffold(
      body: SafeArea(
        child: Column(
          children: [
            CraftBar(
              title: 'Aufmaß',
              onBack: () => Navigator.of(context).pop(),
              onModeChange: widget.onModeChange,
            ),
            Expanded(
              child: SingleChildScrollView(
                controller: _scroll,
                padding: const EdgeInsets.all(CraftDesign.space4),
                keyboardDismissBehavior:
                    ScrollViewKeyboardDismissBehavior.onDrag,
                child: LayoutBuilder(
                  builder: (context, bounds) {
                    final wide =
                        bounds.maxWidth >= 720 &&
                        MediaQuery.textScalerOf(context).scale(16) <= 21;
                    return Center(
                      child: ConstrainedBox(
                        constraints: BoxConstraints(maxWidth: wide ? 900 : 520),
                        child: wide
                            ? Row(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Expanded(child: form),
                                  const SizedBox(width: CraftDesign.space4),
                                  Expanded(child: preview),
                                ],
                              )
                            : Column(
                                crossAxisAlignment: CrossAxisAlignment.stretch,
                                children: [
                                  form,
                                  const SizedBox(height: CraftDesign.space4),
                                  preview,
                                ],
                              ),
                      ),
                    );
                  },
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _shapeButton(String label, {required bool lShape}) {
    final selected = _showLShape == lShape;
    return MergeSemantics(
      child: Semantics(
        selected: selected,
        child: OutlinedButton.icon(
          icon: Icon(
            selected ? Icons.radio_button_checked : Icons.radio_button_unchecked,
            size: 18,
          ),
          label: Text(label),
          onPressed: () => _switchShape(lShape),
          style: selected
              ? OutlinedButton.styleFrom(
                  backgroundColor: CraftDesign.accent,
                  foregroundColor: CraftDesign.onAccent,
                )
              : null,
        ),
      ),
    );
  }

  Widget _form(RectangleSketch sketch) {
    final theme = Theme.of(context);
    final invalid =
        (_length.text.isNotEmpty && sketch.lengthMm == null) ||
        (_width.text.isNotEmpty && sketch.widthMm == null) ||
        (_height.text.isNotEmpty && sketch.heightMm == null);
    return CraftPanel(
      title: 'Rechteck ausmessen',
      children: [
        Text(
          'Gemessene Längen eingeben. Komma und Punkt sind Dezimalzeichen. Die Höhe ist nur für das Volumen erforderlich. Beim Verlassen werden die Eingaben verworfen.',
          style: theme.textTheme.bodyMedium?.copyWith(
            color: theme.colorScheme.onSurfaceVariant,
          ),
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
                  selected: unit == _unit,
                  child: OutlinedButton.icon(
                    icon: unit == _unit
                        ? const Icon(Icons.check, size: 18)
                        : null,
                    label: Text(unit.symbol, semanticsLabel: unit.label),
                    onPressed: invalid ? null : () => _select(unit),
                    style: unit == _unit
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
        const SizedBox(height: CraftDesign.space2),
        if (invalid)
          const Text(
            'Für den Einheitenwechsel ungültige Maße korrigieren oder löschen.',
          ),
        Text(
          switch (_unit) {
            null => 'Zuerst die gemeinsame Einheit wählen.',
            LengthUnit.metres =>
              '0,001 bis 999,999 m · max. 3 Nachkommastellen',
            LengthUnit.centimetres =>
              '0,1 bis 99999,9 cm · max. 1 Nachkommastelle',
            LengthUnit.millimetres => '1 bis 999999 mm · nur ganze Zahlen',
          },
          style: theme.textTheme.bodySmall?.copyWith(
            color: theme.colorScheme.onSurfaceVariant,
          ),
        ),
        _input('length', 'Länge', _length, sketch.lengthMm),
        _input('width', 'Breite', _width, sketch.widthMm),
        _input('height', 'Höhe', _height, sketch.heightMm),
        Material(
          type: MaterialType.transparency,
          child: CheckboxListTile(
            contentPadding: EdgeInsets.zero,
            controlAffinity: ListTileControlAffinity.leading,
            title: const Text('Kontur schließen'),
            value: _closed,
            onChanged: (value) => setState(() => _closed = value!),
          ),
        ),
        OutlinedButton.icon(
          icon: const Icon(Icons.restart_alt, size: 20),
          label: const Text('Zurücksetzen'),
          onPressed: _reset,
        ),
      ],
    );
  }

  Widget _input(
    String id,
    String label,
    TextEditingController field,
    BigInt? mm,
  ) {
    final border = OutlineInputBorder(
      borderRadius: BorderRadius.circular(CraftDesign.radius),
    );
    return Padding(
      padding: const EdgeInsets.only(top: CraftDesign.space4),
      // Keep the editable node, its actions and value, but bind a stable
      // native identifier and exactly one spoken field name to that node.
      child: MergeSemantics(
        child: Semantics(
          identifier: 'craftos.measurement.$id',
          label: _unit == null ? label : '$label, ${_unit!.label}',
          child: TextField(
            controller: field,
            enabled: _unit != null,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            textInputAction: field == _height
                ? TextInputAction.done
                : TextInputAction.next,
            autocorrect: false,
            enableSuggestions: false,
            enableIMEPersonalizedLearning: false,
            autofillHints: null,
            onChanged: (_) => setState(() {}),
            decoration: InputDecoration(
              label: ExcludeSemantics(child: Text(label)),
              suffix: _unit == null
                  ? null
                  : ExcludeSemantics(child: Text(_unit!.symbol)),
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
                  : null,
            ),
          ),
        ),
      ),
    );
  }
}
