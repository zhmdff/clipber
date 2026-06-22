// Global alias declarations to resolve WPF + WinForms namespace conflicts
global using Application    = System.Windows.Application;
global using Clipboard      = System.Windows.Clipboard;
global using MessageBox     = System.Windows.MessageBox;
global using MessageBoxButton  = System.Windows.MessageBoxButton;
global using MessageBoxResult  = System.Windows.MessageBoxResult;
global using MessageBoxImage   = System.Windows.MessageBoxImage;

// Common IO / runtime types (stripped from ImplicitUsings in WPF template)
global using System.IO;
