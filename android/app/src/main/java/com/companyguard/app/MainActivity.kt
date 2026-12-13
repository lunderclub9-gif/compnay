package com.companyguard.app

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.runtime.*
import androidx.lifecycle.viewmodel.compose.viewModel
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.rememberNavController
import com.companyguard.app.ui.screens.DashboardScreen
import com.companyguard.app.ui.screens.LoginScreen
import com.companyguard.app.ui.screens.RemindersScreen
import com.companyguard.app.ui.screens.V1RecordsScreen
import com.companyguard.app.ui.viewmodel.LoginViewModel
import com.companyguard.app.ui.viewmodel.RemindersViewModel

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            val navController = rememberNavController()
            val auth = ServiceLocator.authRepository
            val start = if (auth.isLoggedIn) "dashboard" else "login"

            NavHost(navController = navController, startDestination = start) {
                composable("login") {
                    val loginViewModel: LoginViewModel = viewModel()
                    LoginScreen(loginViewModel) {
                        navController.navigate("dashboard") {
                            popUpTo("login") { inclusive = true }
                        }
                    }
                }
                composable("dashboard") {
                    val expired by auth.sessionExpired.collectAsState()
                    LaunchedEffect(expired) {
                        if (expired) {
                            navController.navigate("login") {
                                popUpTo("dashboard") { inclusive = true }
                            }
                        }
                    }
                    DashboardScreen(
                        onReminders = { navController.navigate("reminders") },
                        onV1Records = { navController.navigate("v1-records") },
                        onLogout = {
                            auth.logout()
                            navController.navigate("login") {
                                popUpTo("dashboard") { inclusive = true }
                            }
                        }
                    )
                }
                composable("reminders") {
                    RemindersScreen(RemindersViewModel()) { navController.popBackStack() }
                }
                composable("v1-records") {
                    V1RecordsScreen(ServiceLocator.v1RecordsRepository) { navController.popBackStack() }
                }
            }
        }
    }
}
