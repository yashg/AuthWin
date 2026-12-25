using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Linq;
using OtpNet;
using System.IO;
using System.Text.Json.Serialization;
using QRCoder;
using Microsoft.Win32;
using ZXing;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Web;
using static QRCoder.QRCodeGenerator;

namespace AuthWin
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        ObservableCollection<Account> accounts = new ObservableCollection<Account>();
        DispatcherTimer timer = new DispatcherTimer();
        DispatcherTimer copiedTimer = new DispatcherTimer();
        DispatcherTimer secretCopiedTimer = new DispatcherTimer();
        VaultSession vaultSession;
        System.Drawing.Bitmap qrCodeImage;
        bool EditMode = false;
        Account editAccount;
        Account copiedAccount;
        Account dragAccount;
        Point dragStart;
        int dropIndex = -1;
        const string DragFormat = "AuthWin.Reorder";
        string AccounsFile = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\AuthWin\\accounts.json";

        public MainWindow()
        {
            InitializeComponent();
            lblVersion.Text = "Version " + GetType().Assembly.GetName().Version.ToString(2);
            secretCopiedTimer.Interval = TimeSpan.FromSeconds(2);
            secretCopiedTimer.Tick += secretCopiedTimer_Tick;
        }

        protected override void OnClosed(EventArgs e)
        {
            vaultSession?.Dispose();
            base.OnClosed(e);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            Hide();
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AccounsFile));
                if (!InitializeVault())
                {
                    Close();
                    return;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open the account file. No data was changed.\n\n" + ex.Message,
                    "AuthWin", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
                return;
            }
            Show();

            for (int i = 0; i < accounts.Count; i++)
            {
                Account acc = accounts[i];
                GenerateCode(acc);
            }
            lbCodes.ItemsSource = accounts;
            CollectionViewSource.GetDefaultView(accounts).Filter = MatchesSearch;
            txtSearch.Focus();
            timer.Tick += timer_Tick;
            timer.Interval = TimeSpan.FromMilliseconds(500);
            timer.Start();

            copiedTimer.Tick += copiedTimer_Tick;
            copiedTimer.Interval = new TimeSpan(0, 0, 2);
        }

        private void btnAdd_Click(object sender, RoutedEventArgs e)
        {
            txtSearch.Clear();
            ClearEntryErrors();
            pnlAccounts.Visibility = Visibility.Collapsed;
            pnlBottom.Visibility = Visibility.Collapsed;
            grdAdd.Visibility = Visibility.Visible;
            grdAddButtons.Visibility = Visibility.Visible;

            txtSecret.IsEnabled = true;
            secretCopiedTimer.Stop();
            txtSecret.Background = null;
            btnCopySecret.Visibility = Visibility.Collapsed;
            txtDuration.IsEnabled = true;
            txtLength.IsEnabled = true;
            cmbAlgo.IsEnabled = true;
            btnAddAccountManual.Visibility = Visibility.Visible;
            btnEditAccount.Visibility = Visibility.Collapsed;

            EditMode = false;
        }

        private void btnBack_Click(object sender, RoutedEventArgs e)
        {
            pnlAccounts.Visibility = Visibility.Visible;
            pnlBottom.Visibility = Visibility.Visible;
            grdAdd.Visibility = Visibility.Collapsed;
            grdManual.Visibility = Visibility.Collapsed;
        }

        private void btnAddManual_Click(object sender, RoutedEventArgs e)
        {
            if (grdManual.Visibility == Visibility.Collapsed) {
                grdManual.Visibility = Visibility.Visible;

                txtName.Text = string.Empty;
                txtIssuer.Text = string.Empty;
                txtSecret.Text = string.Empty;
                txtDuration.Text = "30";
                txtLength.Text = "6";
                cmbAlgo.SelectedIndex = 0;

                txtName.Focus();
            }
        }

        private void lblAdvance_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (grdAdvance.Visibility == Visibility.Collapsed)
            {
                grdAdvance.Visibility = Visibility.Visible;
                lblAdvance.Content = "\u2BC6 Advance";
            }
            else
            {
                grdAdvance.Visibility = Visibility.Collapsed;
                lblAdvance.Content = "\u2BC8 Advance";
            }

        }

        private void btnAddAccountManual_Click(object sender, RoutedEventArgs e)
        {
            bool OK = true;
            Account account = new Account();
            ClearEntryErrors();

            if (string.IsNullOrEmpty(txtName.Text))
            {
                txtName.Background = Brushes.LightCoral;
                OK = false;
            }
            else
            {
                account.Name = txtName.Text.Trim();
                txtName.Background = null;
            }

            /*
            if (string.IsNullOrEmpty(txtIssuer.Text))
            {
                txtIssuer.Background = Brushes.LightCoral;
                OK = false;
            }
            else
            {
                account.Issuer = txtIssuer.Text.Trim();
                txtIssuer.Background = null;
            }*/
            account.Issuer = txtIssuer.Text.Trim();

            if (string.IsNullOrEmpty(txtSecret.Text))
            {
                txtSecret.Background = Brushes.LightCoral;
                OK = false;
            }
            else
            {
                account.Secret = Regex.Replace(txtSecret.Text, @"[\s-]", "");
                if (IsValidSecret(account.Secret))
                {
                    txtSecret.Background = null;
                }
                else
                {
                    txtSecret.Background = Brushes.LightCoral;
                    lblSecretError.Visibility = Visibility.Visible;
                    OK = false;
                }
            }

            if (grdAdvance.Visibility == Visibility.Visible)
            {
                if (!IsNum(txtDuration.Text))
                {
                    txtDuration.Text = "30";
                }
                account.Duration = Int32.Parse(txtDuration.Text);
                int length;
                if (int.TryParse(txtLength.Text, out length) && length >= 6 && length <= 8)
                {
                    account.Length = length;
                }
                else
                {
                    txtLength.Background = Brushes.LightCoral;
                    lblLengthError.Visibility = Visibility.Visible;
                    OK = false;
                }
                account.HashAlgo = (Account.Hash)Enum.ToObject(typeof(Account.Hash), cmbAlgo.SelectedIndex);
            }
            else
            {
                account.Duration = 30;
                account.Length = 6;
                account.HashAlgo = Account.Hash.SHA1;
            }

            if (OK)
            {
                if (!AddAndSave(new List<Account> { account })) return;

                txtName.Text = "";
                txtIssuer.Text = "";
                txtSecret.Text = "";
                txtDuration.Text = "30";
                cmbAlgo.SelectedIndex = 0;
                txtLength.Text = "6";
                pnlAccounts.Visibility = Visibility.Visible;
                pnlBottom.Visibility = Visibility.Visible;
                grdAdd.Visibility = Visibility.Collapsed;
                grdManual.Visibility = Visibility.Collapsed;
            }
        }

        private void ClearEntryErrors()
        {
            txtName.Background = null;
            txtSecret.Background = null;
            txtLength.Background = null;
            lblSecretError.Visibility = Visibility.Collapsed;
            lblLengthError.Visibility = Visibility.Collapsed;
        }

        private static bool IsValidSecret(string secret)
        {
            try
            {
                return !string.IsNullOrEmpty(secret) && Base32Encoding.ToBytes(secret).Length > 0;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private bool IsNum(string txt)
        {
            var isNumeric = int.TryParse(txt, out int n);
            if (isNumeric)
            {
                if (n < 1)
                    return false;
                else
                    return true;
            }
            else
                return false;
        }

        private void GenerateCode(Account acc)
        {
            var base32Bytes = Base32Encoding.ToBytes(acc.Secret);
            var totp = new Totp(base32Bytes, acc.Duration, (OtpHashMode)Enum.ToObject(typeof(OtpHashMode), acc.HashAlgo), acc.Length);
            var totpCode = totp.ComputeTotp();
            acc.Totp = totpCode.ToString().Insert(totpCode.ToString().Length / 2, " ");
            acc.Seconds = totp.RemainingSeconds();
        }

        private string GetUri(Account acc)
        {
            string Uri = new OtpUri(OtpType.Totp, acc.Secret, acc.Name, acc.Issuer, (OtpHashMode)Enum.ToObject(typeof(OtpHashMode), acc.HashAlgo), acc.Length, acc.Duration).ToString();
            // Leave out default values, matching each one in full so that period=300 is kept.
            return Regex.Replace(Uri, "&(algorithm=SHA1|digits=6|period=30)(?=&|$)", "");
        }

        private void timer_Tick(object sender, EventArgs e)
        {
            // Always work from the clock, so codes are right after sleep or a delayed tick.
            foreach (Account acc in accounts) GenerateCode(acc);
        }

        private void copiedTimer_Tick(object sender, EventArgs e)
        {
            copiedTimer.Stop();
            if (copiedAccount != null) copiedAccount.Copied = false;
            copiedAccount = null;
        }

        private void WriteJson()
        {
            var opt = new JsonSerializerOptions() { WriteIndented = true };
            string jsonString = JsonSerializer.Serialize(accounts, opt);
            VaultSession.Save(AccounsFile, vaultSession, jsonString);
        }

        // Shows an error instead of throwing. The caller undoes its change when this returns false.
        private bool TrySave()
        {
            try
            {
                WriteJson();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not save your accounts. The change was not made.\n\n" + ex.Message,
                    "AuthWin", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private bool AddAndSave(List<Account> added)
        {
            foreach (Account acc in added) GenerateCode(acc);
            foreach (Account acc in added) accounts.Add(acc);
            if (TrySave()) return true;
            foreach (Account acc in added) accounts.Remove(acc);
            return false;
        }

        private bool InitializeVault()
        {
            if (!File.Exists(AccounsFile))
            {
                var dialog = new VaultPasswordWindow(true);
                if (dialog.ShowDialog() != true) return false;
                string password = dialog.Password;
                VaultSession session = VaultWorkWindow.Run("Creating your account file...", () =>
                {
                    VaultSession created = VaultSession.Create(password);
                    try
                    {
                        VaultSession.Save(AccounsFile, created, JsonSerializer.Serialize(accounts));
                        return created;
                    }
                    catch
                    {
                        created.Dispose();
                        throw;
                    }
                });
                vaultSession = session;
                return true;
            }

            string contents = File.ReadAllText(AccounsFile);
            if (contents.TrimStart().StartsWith("{"))
            {
                string unlockError = null;
                while (true)
                {
                    var dialog = new VaultPasswordWindow(false, false, unlockError);
                    if (dialog.ShowDialog() != true) return false;
                    string password = dialog.Password;
                    var opened = VaultWorkWindow.Run("Unlocking your accounts...", () =>
                    {
                        string json;
                        VaultSession session;
                        bool matched = VaultSession.TryUnlock(contents, password, out session, out json);
                        return Tuple.Create(matched, session, json);
                    });
                    if (!opened.Item1)
                    {
                        unlockError = "Incorrect password or damaged account file. Please try again.";
                        continue;
                    }
                    var loaded = JsonSerializer.Deserialize<ObservableCollection<Account>>(opened.Item3);
                    if (loaded == null) throw new InvalidDataException("The account data is invalid.");
                    accounts = loaded;
                    vaultSession = opened.Item2;
                    try
                    {
                        VaultSession.RemoveCompletedMigrationBackups(AccounsFile);
                    }
                    catch (IOException)
                    {
                        MessageBox.Show("A legacy migration backup could not be removed. Please check the AuthWin folder in AppData.",
                            "AuthWin", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        MessageBox.Show("A legacy migration backup could not be removed. Please check the AuthWin folder in AppData.",
                            "AuthWin", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    break;
                }
            }
            else
            {
                // This key is used only to read files created by older AuthWin versions.
                const string legacyKey = "0297D45A92EC5382428A1E387FEDC12DE0BBD0DA54E20D9E37D64CD170A5BFC1";
                string json = EncDec.Decrypt(contents, legacyKey).Trim('\0');
                var loaded = JsonSerializer.Deserialize<ObservableCollection<Account>>(json);
                if (loaded == null) throw new InvalidDataException("The legacy account data is invalid.");

                var dialog = new VaultPasswordWindow(true, true);
                if (dialog.ShowDialog() != true) return false;
                string password = dialog.Password;
                VaultSession session = VaultWorkWindow.Run("Protecting your existing accounts...", () =>
                {
                    VaultSession created = VaultSession.Create(password);
                    try
                    {
                        VaultSession.Save(AccounsFile, created, json, true);
                        return created;
                    }
                    catch
                    {
                        created.Dispose();
                        throw;
                    }
                });
                accounts = loaded;
                vaultSession = session;
            }

            return true;
        }

        private bool IsSearching => txtSearch.Text.Length > 0;

        private bool MatchesSearch(object item)
        {
            var acc = (Account)item;
            string text = acc.Name + " " + acc.Issuer;
            return txtSearch.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                .All(term => text.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0);
        }

        private void txtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            CollectionViewSource.GetDefaultView(accounts).Refresh();
            lblNoMatches.Visibility = IsSearching && lbCodes.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void btnClearSearch_Click(object sender, RoutedEventArgs e)
        {
            txtSearch.Clear();
            txtSearch.Focus();
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (pnlAccounts.Visibility != Visibility.Visible) return;

            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                txtSearch.Focus();
                txtSearch.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (IsSearching) txtSearch.Clear();
                else lbCodes.SelectedItem = null;
            }
        }

        private void txtSearch_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                var acc = lbCodes.SelectedItem as Account;
                if (acc == null && IsSearching) acc = lbCodes.Items.Cast<Account>().FirstOrDefault();
                if (acc != null) CopyCode(acc);
                e.Handled = true;
            }
            else if (e.Key == Key.Down && lbCodes.Items.Count > 0)
            {
                if (lbCodes.SelectedItem == null) lbCodes.SelectedIndex = 0;
                FocusAccount((Account)lbCodes.SelectedItem);
                e.Handled = true;
            }
        }

        private void lbCodes_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // A collapsed row keeps the keyboard focus, so prefer it over the selection.
            var acc = (Keyboard.FocusedElement as ListBoxItem)?.DataContext as Account ?? lbCodes.SelectedItem as Account;
            if (acc == null) return;

            if (e.Key == Key.Enter)
            {
                CopyCode(acc);
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Alt && (e.SystemKey == Key.Up || e.SystemKey == Key.Down))
            {
                if (!IsSearching)
                {
                    MoveAccount(acc, accounts.IndexOf(acc) + (e.SystemKey == Key.Up ? -1 : 1));
                    FocusAccount(acc);
                }
                e.Handled = true;
            }
        }

        private void FocusAccount(Account acc)
        {
            lbCodes.ScrollIntoView(acc);
            lbCodes.UpdateLayout();
            (lbCodes.ItemContainerGenerator.ContainerFromItem(acc) as ListBoxItem)?.Focus();
        }

        private void AccountRow_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var row = (ListBoxItem)sender;
            // Let the buttons, icons and drag handle deal with their own clicks.
            for (var d = e.OriginalSource as DependencyObject; d != null && d != row;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            {
                if (d is Button || d is Image || (d as FrameworkElement)?.Name == "dragHandle") return;
            }

            // Treat a double click as one click so the row does not open and close again.
            if (e.ClickCount > 1)
            {
                e.Handled = true;
            }
            else if (row.IsSelected)
            {
                lbCodes.SelectedItem = null;
                e.Handled = true;
            }
        }

        private void btnCopyCode_Click(object sender, RoutedEventArgs e)
        {
            CopyCode((Account)((FrameworkElement)sender).DataContext);
        }

        private void CopyCode(Account acc)
        {
            try
            {
                GenerateCode(acc);
                Clipboard.SetText(acc.Totp.Replace(" ", ""));
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show("Could not copy the code because another program is using the clipboard. Please try again.",
                    "AuthWin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (copiedAccount != null) copiedAccount.Copied = false;
            copiedAccount = acc;
            acc.Copied = true;
            copiedTimer.Stop();
            copiedTimer.Start();
        }

        private void MoveAccount(Account acc, int newIndex)
        {
            int oldIndex = accounts.IndexOf(acc);
            if (oldIndex < 0 || newIndex < 0 || newIndex >= accounts.Count || newIndex == oldIndex) return;

            object selected = lbCodes.SelectedItem;
            accounts.Move(oldIndex, newIndex);
            if (!TrySave()) accounts.Move(newIndex, oldIndex);
            lbCodes.SelectedItem = selected;
        }

        private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var handle = (FrameworkElement)sender;
            dragAccount = (Account)handle.DataContext;
            dragStart = e.GetPosition(this);
            handle.CaptureMouse();
            e.Handled = true;
        }

        private void DragHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            ((FrameworkElement)sender).ReleaseMouseCapture();
            dragAccount = null;
            e.Handled = true;
        }

        private void DragHandle_MouseMove(object sender, MouseEventArgs e)
        {
            var handle = (FrameworkElement)sender;
            if (dragAccount == null || !handle.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            if (Math.Abs(e.GetPosition(this).Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            handle.ReleaseMouseCapture();
            Account acc = dragAccount;
            dropIndex = -1;
            try
            {
                // Only a marker is dragged, so account data can never be dropped into another program.
                DragDrop.DoDragDrop(lbCodes, new DataObject(DragFormat, "reorder"), DragDropEffects.Move);
            }
            finally
            {
                dragAccount = null;
                dropLine.Visibility = Visibility.Collapsed;
            }

            if (dropIndex >= 0)
            {
                // Removing the row first shifts every later position up by one.
                MoveAccount(acc, dropIndex > accounts.IndexOf(acc) ? dropIndex - 1 : dropIndex);
            }
        }

        private void lbCodes_DragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (dragAccount == null || !e.Data.GetDataPresent(DragFormat))
            {
                e.Effects = DragDropEffects.None;
                return;
            }
            e.Effects = DragDropEffects.Move;

            double y = e.GetPosition(lbCodes).Y;
            if (y < 20) ScrollAccounts(-8);
            else if (y > lbCodes.ActualHeight - 20) ScrollAccounts(8);

            double lineY;
            GetDropIndex(y, out lineY);
            dropLine.Margin = new Thickness(2, Math.Max(0, Math.Min(lineY - 1, lbCodes.ActualHeight - 2)), 2, 0);
            dropLine.Visibility = Visibility.Visible;
        }

        private void lbCodes_DragLeave(object sender, DragEventArgs e)
        {
            dropLine.Visibility = Visibility.Collapsed;
        }

        private void lbCodes_Drop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (dragAccount == null || !e.Data.GetDataPresent(DragFormat)) return;
            double lineY;
            dropIndex = GetDropIndex(e.GetPosition(lbCodes).Y, out lineY);
        }

        // Returns the position to insert before, and where to draw the line that marks it.
        private int GetDropIndex(double y, out double lineY)
        {
            int index = -1;
            lineY = 0;
            for (int i = 0; i < accounts.Count; i++)
            {
                // Rows scrolled far out of view have no container.
                var row = lbCodes.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;
                if (row == null) continue;

                double top = row.TranslatePoint(new Point(0, 0), lbCodes).Y;
                if (y < top + row.ActualHeight / 2)
                {
                    lineY = top;
                    return i;
                }
                index = i + 1;
                lineY = top + row.ActualHeight;
            }
            return index;
        }

        private void ScrollAccounts(double offset)
        {
            DependencyObject d = lbCodes;
            while (d != null && !(d is ScrollViewer))
                d = VisualTreeHelper.GetChildrenCount(d) > 0 ? VisualTreeHelper.GetChild(d, 0) : null;
            var viewer = d as ScrollViewer;
            viewer?.ScrollToVerticalOffset(viewer.VerticalOffset + offset);
        }

        private void QR_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            string Uri = GetUri((Account)((FrameworkElement)sender).DataContext);
            txtUri.Text = Uri;

            QRCodeGenerator qrGenerator = new QRCodeGenerator();
            QRCodeData qrCodeData = qrGenerator.CreateQrCode(Uri, QRCodeGenerator.ECCLevel.Q);
            QRCode qrCode = new QRCode(qrCodeData);
            qrCodeImage = qrCode.GetGraphic(10);

            using (var ms = new MemoryStream())
            {
                qrCodeImage.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                ms.Position = 0;

                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.StreamSource = ms;
                bi.EndInit();

                imgQR.Source = bi;
            }

            pnlAccounts.Visibility = Visibility.Collapsed;
            grdQR.Visibility = Visibility.Visible;
            pnlBottom.Visibility = Visibility.Hidden;

            e.Handled = true;
        }

        private void Edit_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
            e.Handled = true;
            editAccount = (Account)((FrameworkElement)sender).DataContext;

            pnlAccounts.Visibility = Visibility.Collapsed;
            pnlBottom.Visibility = Visibility.Collapsed;
            grdAdd.Visibility = Visibility.Visible;
            grdAddButtons.Visibility = Visibility.Hidden;

            EditMode = true;

            txtName.Text = editAccount.Name;
            txtIssuer.Text = editAccount.Issuer;
            txtSecret.Text = editAccount.Secret;
            secretCopiedTimer.Stop();
            ClearEntryErrors();
            txtDuration.Text = editAccount.Duration.ToString();
            txtLength.Text = editAccount.Length.ToString();
            cmbAlgo.SelectedIndex = (int)editAccount.HashAlgo;

            txtSecret.IsEnabled = false;
            btnCopySecret.Visibility = Visibility.Visible;
            txtDuration.IsEnabled = false;
            txtLength.IsEnabled = false;
            cmbAlgo.IsEnabled = false;
            btnAddAccountManual.Visibility = Visibility.Collapsed;
            btnEditAccount.Visibility = Visibility.Visible;

            grdManual.Visibility = Visibility.Visible;
        }

        private void btnCopySecret_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(txtSecret.Text);
            txtSecret.Background = Brushes.LightGreen;
            secretCopiedTimer.Stop();
            secretCopiedTimer.Start();
        }

        private void secretCopiedTimer_Tick(object sender, EventArgs e)
        {
            secretCopiedTimer.Stop();
            txtSecret.Background = null;
        }

        private void Delete_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            var acc = (Account)((FrameworkElement)sender).DataContext;
            string Name = acc.Issuer + " " + acc.Name;
            if (MessageBox.Show(String.Format("Are you sure you want to delete {0}?", Name), "AuthWin", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                int index = accounts.IndexOf(acc);
                accounts.RemoveAt(index);
                if (!TrySave()) accounts.Insert(index, acc);
            }
        }

        private void Image_MouseEnter(object sender, MouseEventArgs e)
        {
            ((Image)sender).Opacity = 1;
        }

        private void Image_MouseLeave(object sender, MouseEventArgs e)
        {
            ((Image)sender).Opacity = 0.4;
        }

        private void btnCloseQR_Click(object sender, RoutedEventArgs e)
        {
            grdQR.Visibility = Visibility.Collapsed;
            pnlAccounts.Visibility = Visibility.Visible;
            pnlBottom.Visibility = Visibility.Visible;
            btnCopyUri.Content = "Copy";
        }

        private void btnCopyUri_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(txtUri.Text);
            btnCopyUri.Content = "Copied";
        }

        private void btnSaveQR_Click(object sender, RoutedEventArgs e)
        {
            if (qrCodeImage != null)
            {
                SaveFileDialog sfd = new SaveFileDialog();
                sfd.AddExtension = true;
                sfd.Filter = "PNG Image|*.png";
                sfd.FileName = "QRCode.png";
                if (sfd.ShowDialog() == true)
                {
                    qrCodeImage.Save(sfd.FileName, System.Drawing.Imaging.ImageFormat.Png);
                }
                sfd = null;
            }
        }

        private void btnScanQR_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = "Images|*.bmp;*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.gif";
            if (ofd.ShowDialog() == true) ImportQrImage(ofd.FileName);
        }

        private void ImportQrImage(string fileName)
        {
            string text;
            try
            {
                using (var bitmap = new System.Drawing.Bitmap(fileName))
                {
                    text = new BarcodeReader().Decode(bitmap)?.Text;
                }
            }
            catch (Exception)
            {
                MessageBox.Show("Could not open this image. The file may be damaged or not an image.", "AuthWin",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (text == null)
            {
                MessageBox.Show("Cannot read the QR code!", "AuthWin", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var found = new List<Account>();
            var skipped = new List<string>();
            if (text.StartsWith("otpauth://totp/"))
            {
                try
                {
                    Account acc = ParseOtpAuthUri(text);
                    GenerateCode(acc);
                    found.Add(acc);
                }
                catch (Exception)
                {
                    MessageBox.Show("This QR code does not contain valid account details.", "AuthWin",
                        MessageBoxButton.OK, MessageBoxImage.Exclamation);
                    return;
                }
            }
            else if (text.StartsWith("otpauth-migration:"))
            {
                try
                {
                    found = ParseGoogleExport(text, skipped);
                }
                catch (Exception)
                {
                    MessageBox.Show("Error reading Google Authenticator code", "AuthWin", MessageBoxButton.OK, MessageBoxImage.Exclamation);
                    return;
                }
            }
            else
            {
                MessageBox.Show("Not a valid QR code", "AuthWin", MessageBoxButton.OK, MessageBoxImage.Exclamation);
                return;
            }

            if (found.Count > 0 && !AddAndSave(found)) return;

            if (skipped.Count > 0)
            {
                MessageBox.Show(string.Format("{0} imported. These accounts were skipped because AuthWin does not support them:\n\n{1}",
                    found.Count, string.Join("\n", skipped)), "AuthWin", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            pnlAccounts.Visibility = Visibility.Visible;
            pnlBottom.Visibility = Visibility.Visible;
            grdAdd.Visibility = Visibility.Collapsed;
            grdManual.Visibility = Visibility.Collapsed;
        }

        private static Account ParseOtpAuthUri(string uri)
        {
            Account acc = new Account();
            string issuer = "";

            uri = uri.Substring("otpauth://totp/".Length);
            int query = uri.IndexOf('?');
            if (query < 0) throw new System.FormatException("The QR code has no account details.");

            foreach (string param in uri.Substring(query + 1).Split('&'))
            {
                string[] parts = param.Split('=');
                if (parts.Length < 2) continue;
                string value = HttpUtility.UrlDecode(parts[1]);
                switch (parts[0].ToLowerInvariant())
                {
                    case "secret":
                        acc.Secret = value;
                        break;
                    case "issuer":
                        issuer = value;
                        break;
                    case "digits":
                        acc.Length = Convert.ToInt32(value);
                        break;
                    case "period":
                        acc.Duration = Convert.ToInt32(value);
                        break;
                    case "algorithm":
                        acc.HashAlgo = (Account.Hash)Enum.Parse(typeof(Account.Hash), value, true);
                        break;
                }
            }

            string[] label = HttpUtility.UrlDecode(uri.Substring(0, query)).Split(':');
            if (label.Length > 1)
            {
                acc.Issuer = label[0];
                acc.Name = label[1];
            }
            else
            {
                acc.Issuer = issuer;
                acc.Name = label[0];
            }
            return acc;
        }

        // Adds a description of each account that cannot be imported to skipped.
        private static List<Account> ParseGoogleExport(string uri, List<string> skipped)
        {
            string data = HttpUtility.UrlDecode(uri.Replace("otpauth-migration://offline?data=", ""));
            MigrationPayload payload = MigrationPayload.Parser.ParseFrom(Convert.FromBase64String(data));

            var found = new List<Account>();
            foreach (var item in payload.OtpParameters)
            {
                var acc = new Account { Name = item.Name, Issuer = item.Issuer };
                string problem = null;

                if (item.Type == MigrationPayload.Types.OtpType.OtpHotp) problem = "counter-based";
                else if (item.Secret.Length == 0) problem = "no secret";
                else acc.Secret = Base32.ToBase32String(item.Secret.ToByteArray());

                // Google's values: 0 = not set, 1 = SHA1, 2 = SHA256, 3 = SHA512, 4 = MD5.
                switch ((int)item.Algorithm)
                {
                    case 0:
                    case 1: acc.HashAlgo = Account.Hash.SHA1; break;
                    case 2: acc.HashAlgo = Account.Hash.SHA256; break;
                    case 3: acc.HashAlgo = Account.Hash.SHA512; break;
                    default: problem = problem ?? "unsupported algorithm"; break;
                }

                // Google's values: 0 = not set, 1 = six digits, 2 = eight digits.
                switch (item.Digits)
                {
                    case 0:
                    case 1: acc.Length = 6; break;
                    case 2: acc.Length = 8; break;
                    default: problem = problem ?? "unsupported code length"; break;
                }

                if (problem == null) found.Add(acc);
                else skipped.Add((item.Name + " " + item.Issuer).Trim() + " (" + problem + ")");
            }
            return found;
        }

        private void btnExport_Click(object sender, RoutedEventArgs e)
        {
            pnlImport.Visibility = Visibility.Collapsed;
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.FileName = "Accounts.json";
            sfd.AddExtension = true;
            sfd.Filter = "JSON File|*.json";
            if (sfd.ShowDialog() == true)
            {
                try
                {
                    if (!string.Equals(System.IO.Path.GetFullPath(sfd.FileName),
                        System.IO.Path.GetFullPath(AccounsFile), StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(AccounsFile, sfd.FileName, true);
                    }
                    MessageBox.Show("Encrypted accounts exported. Keep the vault password safe!", "AuthWin",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not export accounts.\n\n" + ex.Message, "AuthWin",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void btnImport_Click(object sender, RoutedEventArgs e)
        {
            if (pnlImport.Visibility == Visibility.Collapsed)
            {
                pnlImport.Visibility = Visibility.Visible;
            }
            else {
                pnlImport.Visibility = Visibility.Collapsed;
            }
        }

        private void btnEditAccount_Click(object sender, RoutedEventArgs e)
        {
            if (EditMode) {
                if (string.IsNullOrEmpty(txtName.Text))
                {
                    txtName.Background = Brushes.LightCoral;
                    return;
                }
                txtName.Background = null;

                string oldName = editAccount.Name;
                string oldIssuer = editAccount.Issuer;
                editAccount.Name = txtName.Text.Trim();
                editAccount.Issuer = txtIssuer.Text.Trim();
                if (!TrySave())
                {
                    editAccount.Name = oldName;
                    editAccount.Issuer = oldIssuer;
                    return;
                }
                lbCodes.Items.Refresh();

                pnlAccounts.Visibility = Visibility.Visible;
                pnlBottom.Visibility = Visibility.Visible;
                grdAdd.Visibility = Visibility.Collapsed;
                grdManual.Visibility = Visibility.Collapsed;
                grdAddButtons.Visibility = Visibility.Visible;
                btnEditAccount.Visibility = Visibility.Collapsed;
                btnAddAccountManual.Visibility = Visibility.Visible;
                EditMode = false;
            }
        }

        private void lblWeb_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Process.Start("https://authwin.com");
        }

        private void btnImportFinal_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = "JSON File|*.json";
            if (ofd.ShowDialog() == true)
            {
                try
                {
                    string fileContents = File.ReadAllText(ofd.FileName);
                    string jsonString;
                    if (fileContents.TrimStart().StartsWith("{"))
                    {
                        string importError = null;
                        while (true)
                        {
                            var passwordDialog = new VaultPasswordWindow(false, false, importError,
                                "Unlock Imported Accounts", "Enter the password for the file you are importing.");
                            if (passwordDialog.ShowDialog() != true)
                            {
                                pnlImport.Visibility = Visibility.Collapsed;
                                return;
                            }
                            string password = passwordDialog.Password;
                            var opened = VaultWorkWindow.Run("Unlocking imported accounts...", () =>
                            {
                                VaultSession importedSession;
                                string decrypted;
                                bool matched = VaultSession.TryUnlock(fileContents, password, out importedSession, out decrypted);
                                importedSession?.Dispose();
                                return Tuple.Create(matched, decrypted);
                            });
                            if (opened.Item1)
                            {
                                jsonString = opened.Item2;
                                break;
                            }
                            importError = "Incorrect password or damaged account file. Please try again.";
                        }
                    }
                    else if (chkImportPass.IsChecked == true)
                    {
                        if (string.IsNullOrEmpty(txtImportPass.Text))
                            throw new InvalidDataException("Enter the password for the old export file.");
                        string passHash = EncDec.Sha256(txtImportPass.Text.Trim());
                        jsonString = EncDec.Decrypt(fileContents, passHash);
                    }
                    else
                        jsonString = fileContents;

                    var imported = JsonSerializer.Deserialize<ObservableCollection<Account>>(jsonString);
                    if (imported == null) throw new InvalidDataException("The imported account data is invalid.");
                    for (int i = 0; i < imported.Count; i++)
                    {
                        GenerateCode(imported[i]);
                    }

                    var merged = new List<Account>(accounts);
                    merged.AddRange(imported);
                    string mergedJson = JsonSerializer.Serialize(merged, new JsonSerializerOptions { WriteIndented = true });
                    VaultSession.Save(AccounsFile, vaultSession, mergedJson);
                    foreach (Account account in imported) accounts.Add(account);
                    txtSearch.Clear();
                    MessageBox.Show("Accounts imported into the current vault.", "AuthWin",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not import accounts.\n\n" + ex.Message, "AuthWin",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            ofd = null;
            pnlImport.Visibility = Visibility.Collapsed;
        }

        private void chkImportPass_Checked(object sender, RoutedEventArgs e)
        {
            txtImportPass.Visibility = Visibility.Visible;
            txtImportPass.Focus();
        }

        private void chkImportPass_Unchecked(object sender, RoutedEventArgs e)
        {
            txtImportPass.Visibility = Visibility.Hidden;
        }

        private void WriteLog(string message)
        {
            string logMessage = $"{DateTime.Now}: {message}";
            System.IO.File.AppendAllText(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\AuthWin\\log.txt", logMessage + Environment.NewLine);
        }

    }

    public class Account : INotifyPropertyChanged
    {
        public string Name { get; set; }
        public string Issuer { get; set; }
        public string Secret { get; set; }
        public int Duration { get; set; }
        public int Length { get; set; }
        public Hash HashAlgo { get; set; }

        private string _totp;
        [JsonIgnore]
        public string Totp
        {
            get => _totp;
            set
            {
                if (_totp != value)
                {
                    _totp = value;
                    OnPropertyChanged(nameof(Totp));
                }
            }
        }
        [JsonIgnore]
        private int _seconds;
        [JsonIgnore]
        public int Seconds
        {
            get => _seconds;
            set
            {
                if (_seconds != value)
                {
                    _seconds = value;
                    OnPropertyChanged(nameof(Seconds));
                    OnPropertyChanged(nameof(PieGeometry));
                }
            }
        }

        private bool _copied;
        [JsonIgnore]
        public bool Copied
        {
            get => _copied;
            set
            {
                if (_copied != value)
                {
                    _copied = value;
                    OnPropertyChanged(nameof(Copied));
                }
            }
        }

        public enum Hash
        {
            SHA1,
            SHA256,
            SHA512
        }

        public Account()
        {
            Duration = 30;
            Length = 6;
            HashAlgo = Hash.SHA1;
        }

        [JsonIgnore]
        public Geometry PieGeometry
        {
            get
            {
                double percent = (double)Seconds / (Duration > 0 ? Duration : 30);
                double angle = 360 * percent;
                return CreatePieGeometry(16, 16, 15, angle);
            }
        }

        private Geometry CreatePieGeometry(double cx, double cy, double radius, double angle)
        {
            if (angle <= 0) return Geometry.Empty;
            if (angle >= 360) angle = 359.999;

            double radians = (Math.PI / 180) * (angle - 90);
            double x = cx + radius * Math.Cos(radians);
            double y = cy + radius * Math.Sin(radians);

            bool isLargeArc = angle > 180;

            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(new System.Windows.Point(cx, cy), true, true);
                ctx.LineTo(new System.Windows.Point(cx, cy - radius), true, false);
                ctx.ArcTo(new System.Windows.Point(x, y), new System.Windows.Size(radius, radius), 0, isLargeArc, SweepDirection.Clockwise, true, false);
            }
            geom.Freeze();
            return geom;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
