// i_runner.dart
abstract interface class IRunner {
  String runInt32(int x);

  String runString(String x);
}

// leaf.dart
import 'middle.dart';

class Leaf extends Middle {
  String runBoolean(bool b) => 'bool';
}

// middle.dart
import 'i_runner.dart';
import 'root.dart';

class Middle extends Root implements IRunner {
  String runInt32(int x) => 'middle';
}

// root.dart
import 'i_runner.dart';

class Root implements IRunner {
  String runInt32(int x) => 'int';

  String runString(String x) => 'string';
}
