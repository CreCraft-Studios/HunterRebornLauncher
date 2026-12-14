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
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CreCraftStudios.HunterReborn.Launcher.Security.Certificate
{
    internal class Certificate
    {
        public static X509Certificate2 Generate(X509Certificate2 root) {
            using var key = RSA.Create(3072);

            var request = new CertificateRequest(
                "CN=*.thehunter.com",
                key,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);

            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(
                certificateAuthority: false,
                hasPathLengthConstraint: false,
                pathLengthConstraint: 0,
                critical: true));

            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));

            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, critical: false));

            var san = new SubjectAlternativeNameBuilder();
            san.AddDnsName("*.thehunter.com");
            san.AddDnsName("thehunter.com");

            request.CertificateExtensions.Add(san.Build());

            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));

            var notBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
            var notAfter = Utils.MinDateTimeOffset(DateTimeOffset.UtcNow.AddMonths(10), new DateTimeOffset(root.NotAfter.ToUniversalTime()).AddMinutes(-1));
            var cert = request.Create(root, notBefore, notAfter, RandomNumberGenerator.GetBytes(16));

            return cert.CopyWithPrivateKey(key);
        }

        public static void Write(X509Certificate2 cert, X509Certificate2 inter) {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Nginx", "ssl");

            Directory.CreateDirectory(dir);

            string certPath = Path.Combine(dir, "thehunter.com.crt");
            string keyPath = Path.Combine(dir, "thehunter.com.key");

            string certChain = cert.ExportCertificatePem() +
                Environment.NewLine +
                inter.ExportCertificatePem();

            File.WriteAllText(certPath, certChain);

            using RSA key = cert.GetRSAPrivateKey() ?? throw new InvalidOperationException("Certificate has no RSA private key");

            File.WriteAllText(keyPath, key.ExportPkcs8PrivateKeyPem());
        }
    }
}