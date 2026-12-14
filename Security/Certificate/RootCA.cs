// Copyright (C) 2026 CreCraft Studios
//
// This file is part of Hunter Reborn Launcher.
//
// Hunter Reborn Launcher is free software: you can redistribute it
// and/or modify it under the terms of the GNU General Public License
// as published by the Free Software Foundation, either version 3
// of the License, or (at your option) any later version.
//
// This program is distributed WITHOUT ANY WARRANTY.
// See the LICENSE file for details.
using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.IO;
using Microsoft.Web.WebView2.Core;
using System.Windows.Forms;

namespace CreCraftStudios.HunterReborn.Launcher.Security.Certificate
{
    internal class RootCA
    {
        private static readonly string subject = "Hunter Reborn CA for theHunter";
        private static readonly string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Nginx", "ssl", "rootCA.pfx");
        private static readonly string oldPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Nginx", "ssl", "root.pfx");

        public static X509Certificate2 GetOrCreate() {
            if (File.Exists(oldPath)) { 
                var oldRoot = X509CertificateLoader.LoadPkcs12FromFile(oldPath, string.Empty);
                MessageBox.Show("An outdated Hunter Reborn root certificate has been detected on your system.\r\n\r\n" +
                    "Hunter Reborn has updated its certificate management to use the Windows Certificate Store and Windows Encryption API.\r\n\r\n" +
                    "The previous root certificate is no longer required and must be removed from the trusted certificate store to prevent conflicts with the new security system.\r\n\r\n" +
                    "Hunter Reborn will now attempt to remove the outdated certificate automatically.\r\n\r\n" +
                    "Windows will ask you if you want to delete the following certificate, click yes", "Outdated root certificate", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Remove(oldRoot);
                File.Delete(oldPath);
            }

            if (File.Exists(path)) {
                try
                {
                    X509Certificate2? existing = Find();

                    if (existing != null)
                    {
                        if (IsValid(existing) &&
                            existing.HasPrivateKey &&
                            IsCA(existing) &&
                            !NeedToRenew(existing))
                        {

                            if (!IsInstalled(existing))
                                Install(existing);

                            return existing;
                        }

                        Remove(existing);
                        existing.Dispose();
                    }
                }
                catch (CryptographicException err) {
#if RELEASE
                    MessageBox.Show($"An error has occurred with cryptographic.\n\nMessage: {err.Message}", "Unknown Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
#else
                    MessageBox.Show($"An error has occurred with cryptographic.\n\nMessage: {err.Message}\nTrace: {err.StackTrace}", "Unknown Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
#endif
                }
            }

            X509Certificate2 root = Generate();
            Install(root);
            Save(root);

            return root;
        }

        private static void Save(X509Certificate2 root)
        {
            CertificateStorage.Save(root, path);
        }

        private static void Install(X509Certificate2 root) {
            using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);

            var existing = store.Certificates.Find(X509FindType.FindByThumbprint, root.Thumbprint, validOnly: false);
            if (existing.Count < 1)
                MessageBox.Show("Hunter Reborn is going to attempt to install certificates on your local machine.\n\nThis is needed in order for theHunter classic game to trust the connection from the client to the nginx reverse proxy running on your machine.\n\nThis is only for the local communication between the game and Nginx");

            if (existing.Count == 0)
            {
                var publicCert = X509CertificateLoader.LoadCertificate(root.Export(X509ContentType.Cert));

                store.Add(publicCert);
            }
        }

        private static X509Certificate2? Find() {
            if (!File.Exists(path))
                return null;

            return CertificateStorage.Load(path);
        }

        public static X509Certificate2 Generate() {
            using var key = RSA.Create(4096);

            var request = new CertificateRequest(
                    $"CN={subject}",
                    key,
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1
                );

            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(
                 certificateAuthority: true,
                 hasPathLengthConstraint: true,
                 pathLengthConstraint: 1,
                 critical: true
                ));

            request.CertificateExtensions.Add(new X509KeyUsageExtension(
                X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign,
                critical: true
                ));

            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));

            return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
        }

        private static bool IsCA(X509Certificate2 cert) {
            foreach (X509Extension ext in cert.Extensions) {
                if (ext is X509BasicConstraintsExtension con)
                    return con.CertificateAuthority;
            }

            return false;
        }

        private static void Remove(X509Certificate2 root) {
            using (var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser)) {
                store.Open(OpenFlags.ReadWrite);

                var matches = store.Certificates.Find(
                    X509FindType.FindByThumbprint,
                    root.Thumbprint,
                    validOnly: false);

                foreach(var cert in matches)
                    store.Remove(cert);
            }
        }

        public static bool IsInstalled(X509Certificate2 root) {
            using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);

            store.Open(OpenFlags.ReadOnly);

            return store.Certificates.Find(X509FindType.FindByThumbprint, root.Thumbprint, validOnly: false).Count > 0;
        }

        public static bool IsValid(X509Certificate2 cert) { 
            DateTime now = DateTime.UtcNow;

            return now >= cert.NotBefore.ToUniversalTime() && now <= cert.NotAfter.ToUniversalTime();
        }

        public static bool NeedToRenew(X509Certificate2 cert) {
            DateTime now = DateTime.UtcNow;
            DateTime renewDate = cert.NotAfter.ToUniversalTime().AddDays(-30);
            return now >= renewDate;
        }
    }
}