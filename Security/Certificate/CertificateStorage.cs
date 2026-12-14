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
    internal static class CertificateStorage
    {
        public static void Save(X509Certificate2 cert, string path)
        {
            byte[] pfx = cert.Export(X509ContentType.Pfx);
            byte[] protectedData = ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser);

            string? dir = Path.GetDirectoryName(path);

            if (dir!=null)
                Directory.CreateDirectory(dir);

            File.WriteAllBytes(path, protectedData);
            CryptographicOperations.ZeroMemory(pfx);
        }

        public static X509Certificate2? Load(string path)
        {
            if (!File.Exists(path))
                return null;

            byte[] protectedData = File.ReadAllBytes(path);

            byte[] pfx = ProtectedData.Unprotect(protectedData, null, DataProtectionScope.CurrentUser);

            try {
                return X509CertificateLoader.LoadPkcs12(pfx, String.Empty, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
            } finally {
                CryptographicOperations.ZeroMemory(pfx);
            }
        }
    }
}