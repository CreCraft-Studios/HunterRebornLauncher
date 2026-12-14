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
using System.Formats.Asn1;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Windows.Forms;

namespace CreCraftStudios.HunterReborn.Launcher.Security.Certificate
{
    internal class IntermediateCA
    {
        private static readonly string subject = "Hunter Rebon Intermediate CA for theHunter";

        private static readonly string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Nginx", "ssl", "intermediate.pfx.dpapi");

        public static X509Certificate2 GetOrCreate(X509Certificate2 root) {
            if (!root.HasPrivateKey)
                throw new CryptographicException("Root CA does not have it's private key");

            if (File.Exists(path)) {
                try
                {
                    var existing = CertificateStorage.Load(path);

                    if (RootCA.IsValid(existing) &&
                        existing.HasPrivateKey &&
                        IsValidIntermediate(existing, root))
                        return existing;

                    existing.Dispose();
                }
                catch (CryptographicException err) {
#if RELEASE
                    MessageBox.Show($"An error has occurred with cryptographic.\n\nMessage: {err.Message}", "Unknown Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
#else
                    MessageBox.Show($"An error has occurred with cryptographic.\n\nMessage: {err.Message}\nTrace: {err.StackTrace}", "Unknown Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
#endif
                }
            }

            var inter = Generate(root);
            CertificateStorage.Save(inter, path);
            return inter;
        }

        public static X509Certificate2 Generate(X509Certificate2 root) {
            using RSA key = RSA.Create(3072);

            var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(
                certificateAuthority: true,
                hasPathLengthConstraint: true,
                pathLengthConstraint: 0,
                critical: true));

            request.CertificateExtensions.Add(new X509KeyUsageExtension(
                X509KeyUsageFlags.KeyCertSign |
                X509KeyUsageFlags.CrlSign,
                critical: true));

            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));

            request.CertificateExtensions.Add(CreateNameConstrains());
            var notBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
            var notAfter = Utils.MinDateTimeOffset(DateTimeOffset.UtcNow.AddMonths(10), new DateTimeOffset(root.NotAfter.ToUniversalTime()).AddMinutes(-1));
            var inter = request.Create(root, notBefore, notAfter, RandomNumberGenerator.GetBytes(16));

            return inter.CopyWithPrivateKey(key);
        }

        private static X509Extension CreateNameConstrains() {
            var writer = new AsnWriter(AsnEncodingRules.DER);

            writer.PushSequence();

            writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true));

            string[] permittedDomains = {"thehunter.com", ".thehunter.com" };

            foreach (string domain in permittedDomains) {
                writer.PushSequence();

                writer.WriteCharacterString(
                        UniversalTagNumber.IA5String, domain, new Asn1Tag(
                                TagClass.ContextSpecific, 2
                            )
                    );

                writer.PopSequence();
            }

            writer.PopSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true));

            writer.PopSequence();

            return new X509Extension("2.5.29.30", writer.Encode(), critical: true);
        }

        private static bool IsValidIntermediate(X509Certificate2 inter, X509Certificate2 root) {
            if (!IsCA(inter))
                return false;

            bool hasNameConstrains = false;

            foreach (X509Extension ext in inter.Extensions) {
                if (ext.Oid?.Value == "2.5.29.30" && ext.Critical) {
                    hasNameConstrains = true;
                    break;
                }
            }

            if (!hasNameConstrains)
                return false;

            using var chain = new X509Chain();

            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(root);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

            return chain.Build(inter);
        }

        private static bool IsCA(X509Certificate2 cert) {
            foreach (X509Extension ext in cert.Extensions) {
                if (ext is X509BasicConstraintsExtension con)
                    return con.CertificateAuthority;
            }

            return false;
        }
    }
}