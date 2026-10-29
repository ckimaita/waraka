using System.Security.Cryptography;
using System.Text;

namespace App.Platform.Security;

public sealed class PortableDataProtector(string applicationName = "Waraka") : IDataProtector
{
	private readonly byte[] key = DeriveKey(applicationName);

	public byte[] Protect(byte[] userData)
	{
		ArgumentNullException.ThrowIfNull(userData);
		var nonce = RandomNumberGenerator.GetBytes(12);
		var cipherText = new byte[userData.Length];
		var tag = new byte[16];
		using var aes = new AesGcm(key, tag.Length);
		aes.Encrypt(nonce, userData, cipherText, tag);
		return [.. nonce, .. tag, .. cipherText];
	}

	public byte[] Unprotect(byte[] encryptedData)
	{
		ArgumentNullException.ThrowIfNull(encryptedData);
		if (encryptedData.Length < 28)
		{
			throw new CryptographicException("The protected secret payload is invalid.");
		}

		var nonce = encryptedData[..12];
		var tag = encryptedData[12..28];
		var cipherText = encryptedData[28..];
		var plainText = new byte[cipherText.Length];
		using var aes = new AesGcm(key, tag.Length);
		aes.Decrypt(nonce, cipherText, tag, plainText);
		return plainText;
	}

	private static byte[] DeriveKey(string applicationName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(applicationName);
		var identity = string.Join("\n", applicationName,
			Environment.MachineName,
			Environment.UserName,
			Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
		return SHA256.HashData(Encoding.UTF8.GetBytes(identity));
	}
}
