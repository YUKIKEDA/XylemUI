// The widget windows of XylemUI's row M1b (Issue #1769; the same as benchmarks/XylemUI.E2E/WidgetApps.cs) in Flutter with
// Material 3, for the measurements from outside the process (`external`, `input-latency`). Each window's client area is
// 1,860 x 980 logical pixels (build.ps1 sizes the runner's window for it) and starts with the marker of M1a's scene: a box of
// 40 x 40 at the client area's top left in #3366CC, which the space key switches to #CC6633 and back. The scene's own key (T or
// C) switches the marker too, in the same setState as its change, so that `input-latency --key` times the key to the first
// present of the frame that shows the change.
//
//   --buttons  1,000 FilledButtons of 64 x 24 over their numbers 000 to 999 in Segoe UI at 12 px, in rows of 28 with a gap of 2
//              under the marker. The theme is the light one; the T key switches it to the dark one and back, with no animation
//              (MaterialApp animates a theme change for 200 ms unless told otherwise; XylemUI and Avalonia switch at once).
//   --texts    10,000 Texts in 100 rows of 100 under the marker, each with a text of its own ("日本語の文字" and its number in
//              kanji digits, 〇 to 九, so that every framework breaks after every character: see WidgetApps.cs) in Yu Gothic UI at 14 px, wrapped, each Expanded in its Row, so that each is 1 % of its row wide (18.6 px) as in
//              XylemUI. The C key changes every text at once to another of the same length and back.
//
// The keys are read by a handler of HardwareKeyboard, before the focused widget: a focused button would take the space key as
// its activation otherwise (XylemUI reads them in the capture phase, Avalonia in the tunnel phase).
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

const Color _marker = Color(0xFF3366CC);
const Color _switched = Color(0xFFCC6633);
const int _buttonCount = 1000;
const int _buttonsPerRow = 28;
const int _textRows = 100;
const int _textColumns = 100;

class WidgetScenes extends StatefulWidget {
  const WidgetScenes({super.key, required this.buttons});

  final bool buttons;

  @override
  State<WidgetScenes> createState() => _WidgetScenesState();
}

class _WidgetScenesState extends State<WidgetScenes> {
  bool _marked = false;
  bool _dark = false;
  bool _other = false;

  @override
  void initState() {
    super.initState();
    HardwareKeyboard.instance.addHandler(_onKey);
  }

  @override
  void dispose() {
    HardwareKeyboard.instance.removeHandler(_onKey);
    super.dispose();
  }

  // A key held down repeats nothing (KeyRepeatEvent is not a KeyDownEvent).
  bool _onKey(KeyEvent event) {
    if (event is! KeyDownEvent) {
      return false;
    }

    final LogicalKeyboardKey key = event.logicalKey;
    if (key == LogicalKeyboardKey.space) {
      setState(() => _marked = !_marked);
      return true;
    }

    if (widget.buttons && key == LogicalKeyboardKey.keyT) {
      setState(() {
        _dark = !_dark;
        _marked = !_marked;
      });
      return true;
    }

    if (!widget.buttons && key == LogicalKeyboardKey.keyC) {
      setState(() {
        _other = !_other;
        _marked = !_marked;
      });
      return true;
    }

    return false;
  }

  @override
  Widget build(BuildContext context) => MaterialApp(
        debugShowCheckedModeBanner: false,
        theme: ThemeData(brightness: Brightness.light, useMaterial3: true),
        darkTheme: ThemeData(brightness: Brightness.dark, useMaterial3: true),
        themeMode: _dark ? ThemeMode.dark : ThemeMode.light,
        themeAnimationDuration: Duration.zero,
        home: Scaffold(body: widget.buttons ? _buttons() : _texts()),
      );

  // The number in five kanji digits, 〇〇〇〇〇 to 九九九九九 (as WidgetApps.cs).
  static String _kanjiDigits(int number) {
    const String digits = '〇一二三四五六七八九';
    final List<String> text = List<String>.filled(5, '');
    for (int i = 4; i >= 0; i--) {
      text[i] = digits[number % 10];
      number ~/= 10;
    }

    return text.join();
  }

  Widget _markerBox() => Container(width: 40, height: 40, color: _marked ? _switched : _marker);

  Widget _buttons() {
    final ButtonStyle style = FilledButton.styleFrom(
      fixedSize: const Size(64, 24),
      minimumSize: const Size(64, 24),
      padding: const EdgeInsets.symmetric(horizontal: 8),
      tapTargetSize: MaterialTapTargetSize.shrinkWrap,
      visualDensity: VisualDensity.standard,
      textStyle: const TextStyle(fontFamily: 'Segoe UI', fontSize: 12),
    );
    final List<Widget> rows = <Widget>[_markerBox()];
    for (int start = 0; start < _buttonCount; start += _buttonsPerRow) {
      final int end = start + _buttonsPerRow < _buttonCount ? start + _buttonsPerRow : _buttonCount;
      rows.add(Row(
        spacing: 2,
        mainAxisSize: MainAxisSize.min,
        children: <Widget>[
          for (int index = start; index < end; index++)
            FilledButton(onPressed: () {}, style: style, child: Text(index.toString().padLeft(3, '0'))),
        ],
      ));
    }

    return Column(spacing: 2, crossAxisAlignment: CrossAxisAlignment.start, children: rows);
  }

  Widget _texts() {
    const TextStyle style = TextStyle(fontFamily: 'Yu Gothic UI', fontSize: 14, locale: Locale('ja'));
    const String first = '日本語の文字';
    const String second = '日本語の言葉';
    final List<Widget> rows = <Widget>[_markerBox()];
    for (int r = 0; r < _textRows; r++) {
      rows.add(Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          for (int c = 0; c < _textColumns; c++)
            Expanded(
              child: Text(
                '${_other ? second : first}${_kanjiDigits((r * _textColumns) + c)}',
                style: style,
                softWrap: true,
              ),
            ),
        ],
      ));
    }

    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: rows);
  }
}
