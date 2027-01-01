// The comparison scene in Flutter (XylemUI roadmap row M1a; the same as benchmarks/XylemUI.E2E/Scene.cs): an 800 x 600 window
// cleared to #2A2A2A, the marker #3366CC at (0, 0, 40, 40), 1,000 rectangles that move with the frame, and one line of Japanese
// text at 24 px at (60, 30) in the test font. Animated by a ticker; with --static it draws once and stays idle. The space key
// switches the marker to #CC6633 and back (the input measurement, row R3). With --layout <file>
// it shows nothing: it times the layout of XylemUI's layout scene (row L1a, layout_scene.dart), writes one JSON line, and exits.
// With --text [--dark] it shows the text scene of the rendering comparison instead (row T4, text_scene.dart). With --buttons or
// --texts it shows a widget window of row M1b instead (widget_scenes.dart).
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter/scheduler.dart';
import 'package:flutter/services.dart';

import 'layout_scene.dart';
import 'text_scene.dart';
import 'widget_scenes.dart';

void main(List<String> args) {
  final layout = args.indexOf('--layout');
  if (layout >= 0) {
    runLayoutScene(args[layout + 1]);
    exit(0);
  }

  if (args.contains('--text')) {
    runApp(TextScene(dark: args.contains('--dark')));
    return;
  }

  if (args.contains('--buttons') || args.contains('--texts')) {
    runApp(WidgetScenes(buttons: args.contains('--buttons')));
    return;
  }

  runApp(SceneApp(isStatic: args.contains('--static')));
}

class SceneApp extends StatelessWidget {
  const SceneApp({super.key, required this.isStatic});

  final bool isStatic;

  @override
  Widget build(BuildContext context) => Directionality(
        textDirection: TextDirection.ltr,
        child: Scene(isStatic: isStatic),
      );
}

class Scene extends StatefulWidget {
  const Scene({super.key, required this.isStatic});

  final bool isStatic;

  @override
  State<Scene> createState() => _SceneState();
}

class _SceneState extends State<Scene> with SingleTickerProviderStateMixin {
  Ticker? _ticker;
  int _frame = 0;
  bool _pressed = false;

  @override
  void initState() {
    super.initState();
    if (!widget.isStatic) {
      _ticker = createTicker((_) => setState(() => _frame++))..start();
    }
  }

  @override
  void dispose() {
    _ticker?.dispose();
    super.dispose();
  }

  // The space key switches the marker's color (the input measurement, XylemUI roadmap row R3).
  @override
  Widget build(BuildContext context) => Focus(
        autofocus: true,
        onKeyEvent: (node, event) {
          if (event is KeyDownEvent && event.logicalKey == LogicalKeyboardKey.space) {
            setState(() => _pressed = !_pressed);
            return KeyEventResult.handled;
          }

          return KeyEventResult.ignored;
        },
        child: CustomPaint(painter: ScenePainter(_frame, _pressed), size: Size.infinite),
      );
}

class ScenePainter extends CustomPainter {
  ScenePainter(this.frame, this.pressed);

  final int frame;
  final bool pressed;

  static final Paint _clear = Paint()..color = const Color(0xFF2A2A2A);
  static final Paint _marker = Paint()..color = const Color(0xFF3366CC);
  static final Paint _pressedMarker = Paint()..color = const Color(0xFFCC6633);
  static final Paint _red = Paint()..color = const Color(0xFFCC3333);
  static final Paint _green = Paint()..color = const Color(0xFF33AA66);

  @override
  void paint(Canvas canvas, Size size) {
    canvas.drawRect(Offset.zero & size, _clear);
    canvas.drawRect(const Rect.fromLTWH(0, 0, 40, 40), pressed ? _pressedMarker : _marker);
    final double width = size.width;
    final double height = size.height;
    for (int i = 0; i < 1000; i++) {
      final double x = ((i * 37) + (frame * 3)) % (width - 20).clamp(1, double.infinity);
      final double y = 50 + ((i * 11) % (height - 70).clamp(1, double.infinity));
      canvas.drawRect(Rect.fromLTWH(x, y, 16, 16), (i & 1) == 0 ? _red : _green);
    }

    final TextPainter text = TextPainter(
      text: const TextSpan(
        text: 'Hello, World! 日本語のテキスト',
        style: TextStyle(fontFamily: 'XylemUITest', fontSize: 24, color: Color(0xFFE8E8E8)),
      ),
      textDirection: TextDirection.ltr,
    )..layout();
    final double baseline = text.computeDistanceToActualBaseline(TextBaseline.alphabetic);
    text.paint(canvas, Offset(60, 30 - baseline));
  }

  @override
  bool shouldRepaint(ScenePainter old) => old.frame != frame || old.pressed != pressed;
}
