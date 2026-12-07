export function validateEmail(email) {
  return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim()) ? "" : "Enter a valid email address.";
}

export function validateLogin(email, password) {
  return validateEmail(email) || (!password ? "Enter your password." : "");
}

export function validateRegistration(email, password, confirmation) {
  return validateEmail(email)
    || (password.length < 12 ? "Use a password with at least 12 characters." : "")
    || (confirmation !== password ? "Your passwords do not match." : "");
}
