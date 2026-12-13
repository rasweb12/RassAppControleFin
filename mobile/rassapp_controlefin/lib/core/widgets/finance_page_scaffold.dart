import 'package:flutter/material.dart';

/// Keeps scrolling content outside system navigation and the primary action.
/// The action retains its appearance but occupies its own layout space.
class FinancePageScaffold extends StatelessWidget {
  const FinancePageScaffold({
    required this.body,
    this.appBar,
    this.bottomNavigationBar,
    this.primaryAction,
    super.key,
  });

  final Widget body;
  final PreferredSizeWidget? appBar;
  final Widget? bottomNavigationBar;
  final Widget? primaryAction;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: appBar,
    body: SafeArea(top: false, child: body),
    bottomNavigationBar: bottomNavigationBar == null && primaryAction == null
        ? null
        : SafeArea(
            top: false,
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (primaryAction != null)
                  Padding(
                    padding: const EdgeInsets.symmetric(
                      horizontal: 16,
                      vertical: 8,
                    ),
                    child: Align(
                      alignment: AlignmentDirectional.centerEnd,
                      child: primaryAction,
                    ),
                  ),
                ?bottomNavigationBar,
              ],
            ),
          ),
  );
}
