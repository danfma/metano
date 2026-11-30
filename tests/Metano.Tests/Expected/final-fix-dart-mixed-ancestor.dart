// leaf.dart
import 'root.dart';

class Leaf extends Root {
  String runBoolean(bool b) => 'bool';
}

// root.dart
class Root {
  String runInt32(int x) => 'int';

  static String runString(String x) => 'string';
}
