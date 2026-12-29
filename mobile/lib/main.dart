import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

import 'api.dart';
import 'screens/login.dart';
import 'screens/shell.dart';
import 'ui.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  runApp(ShipApp(api: Api()..start()));
}

class ShipApp extends StatelessWidget {
  const ShipApp({super.key, required this.api});
  final Api api;

  ThemeData get _theme {
    const big = Size(64, 52);
    final shape = RoundedRectangleBorder(borderRadius: BorderRadius.circular(4));
    const label = TextStyle(fontFamily: 'Overpass', fontSize: 16, fontWeight: FontWeight.w600);
    return ThemeData(
      fontFamily: 'Overpass',
      colorScheme: ColorScheme.fromSeed(seedColor: hoa, primary: hoa, secondary: hoa, error: rust, surface: Colors.white),
      scaffoldBackgroundColor: ground,
      appBarTheme: const AppBarTheme(backgroundColor: ink, foregroundColor: Colors.white, titleTextStyle: TextStyle(fontFamily: 'Overpass', fontSize: 21, fontWeight: FontWeight.w700, color: Colors.white)),
      navigationBarTheme: const NavigationBarThemeData(backgroundColor: Colors.white, indicatorColor: blush),
      inputDecorationTheme: InputDecorationTheme(filled: true, fillColor: Colors.white, border: OutlineInputBorder(borderRadius: BorderRadius.circular(4))),
      filledButtonTheme: FilledButtonThemeData(style: FilledButton.styleFrom(minimumSize: big, shape: shape, textStyle: label)),
      outlinedButtonTheme: OutlinedButtonThemeData(style: OutlinedButton.styleFrom(minimumSize: big, shape: shape, textStyle: label, foregroundColor: ink)),
      snackBarTheme: const SnackBarThemeData(behavior: SnackBarBehavior.floating),
    );
  }

  @override
  Widget build(BuildContext context) => ApiScope(
        api: api,
        child: ListenableBuilder(
          listenable: api,
          builder: (context, _) => MaterialApp(
            title: 'ShipHub',
            debugShowCheckedModeBanner: false,
            theme: _theme,
            locale: const Locale('vi'),
            supportedLocales: const [Locale('vi')],
            localizationsDelegates: GlobalMaterialLocalizations.delegates,
            home: const Gate(),
          ),
        ),
      );
}

class Gate extends StatefulWidget {
  const Gate({super.key});
  @override
  State<Gate> createState() => _GateState();
}

class _GateState extends State<Gate> {
  bool _wasIn = false;
  @override
  Widget build(BuildContext context) {
    final api = ApiScope.of(context);
    // Hết phiên khi đang ở màn hình con: đóng hết để quay về đăng nhập.
    if (_wasIn && !api.signedIn) WidgetsBinding.instance.addPostFrameCallback((_) { if (context.mounted) Navigator.of(context).popUntil((r) => r.isFirst); });
    _wasIn = api.signedIn;
    if (!api.ready) return const Scaffold(body: Center(child: CircularProgressIndicator()));
    if (!api.signedIn) return const LoginScreen();
    if (api.kind == 'staff' && api.me?['user']?['mustChangePassword'] == true) return const PasswordScreen(forced: true);
    return Shell(key: ValueKey(api.kind));
  }
}
