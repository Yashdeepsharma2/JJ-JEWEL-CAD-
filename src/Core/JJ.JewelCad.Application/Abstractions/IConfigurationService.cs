namespace JJ.JewelCad.Application.Abstractions;

public interface IConfigurationService
{
    T GetRequired<T>() where T : class;
    T? Get<T>() where T : class;
    string EnvironmentName { get; }
    string ApplicationName { get; }
}
